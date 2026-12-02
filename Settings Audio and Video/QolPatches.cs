using System;
using System.Collections.Generic;
using System.Reflection;
using CurvedUI;
using HarmonyLib;
using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CW_NativeOptionsAudioVideo
{
    internal static class LobbyHelper
    {
        private static bool _isSurfaceScene;

        /// <summary>Se actualiza solo al cargar escena para evitar marshal/alloc de Scene.name en cada frame.</summary>
        public static void OnSceneLoaded(Scene scene)
        {
            _isSurfaceScene = string.Equals(scene.name, "SurfaceScene", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Doble verificacion estricta (0 GC alloc): solo true en el lobby/casa (SurfaceScene).
        /// Garantiza que ningun ajuste de lobby afecte las expediciones al Old World.
        /// </summary>
        public static bool IsInSurfaceLobby() => _isSurfaceScene && SurfaceNetworkHandler.Instance != null;
    }

    // ------------------------------------------------------------------
    // 1. Lobby: Estamina infinita, Velocidad y Salto (SOLO en SurfaceScene)
    // ------------------------------------------------------------------

    [HarmonyPatch(typeof(PlayerController), "MovementStateChanges")]
    internal static class LobbyInfiniteStaminaPatch
    {
        private static readonly FieldInfo? PlayerField = AccessTools.Field(typeof(PlayerController), "player");

        private static void Prefix(PlayerController __instance)
        {
            if (ModConfig.LobbyInfiniteStamina == null || !ModConfig.LobbyInfiniteStamina.Value)
                return;
            if (__instance == null || !LobbyHelper.IsInSurfaceLobby())
                return;

            Player? player = PlayerField?.GetValue(__instance) as Player;
            if (player == null || player.data == null)
                return;

            player.data.currentStamina = __instance.maxStamina;
            player.data.staminaDepleated = false;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "Movement")]
    internal static class LobbyMoveSpeedPatch
    {
        private static void Prefix(PlayerController __instance, out float __state)
        {
            __state = -1f;
            if (ModConfig.LobbyMoveSpeed == null || __instance == null)
                return;
            float mul = ModConfig.LobbyMoveSpeed.Value;
            if (mul <= 1.01f || !LobbyHelper.IsInSurfaceLobby())
                return;

            __state = __instance.movementForce;
            __instance.movementForce = __state * mul;
        }

        private static void Postfix(PlayerController __instance, float __state)
        {
            if (__state >= 0f && __instance != null)
                __instance.movementForce = __state;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "TryJump")]
    internal static class LobbyJumpImpulsePatch
    {
        private static void Prefix(PlayerController __instance, out float __state)
        {
            __state = -1f;
            if (ModConfig.LobbyJumpMultiplier == null || __instance == null)
                return;
            float mul = ModConfig.LobbyJumpMultiplier.Value;
            if (mul <= 1.01f || !LobbyHelper.IsInSurfaceLobby())
                return;

            __state = __instance.jumpImpulse;
            __instance.jumpImpulse = __state * mul;
        }

        private static void Postfix(PlayerController __instance, float __state)
        {
            if (__state >= 0f && __instance != null)
                __instance.jumpImpulse = __state;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "ApplyJumpForce")]
    internal static class LobbyJumpForceOverTimePatch
    {
        private static void Prefix(PlayerController __instance, out float __state)
        {
            __state = -1f;
            if (ModConfig.LobbyJumpMultiplier == null || __instance == null)
                return;
            float mul = ModConfig.LobbyJumpMultiplier.Value;
            if (mul <= 1.01f || !LobbyHelper.IsInSurfaceLobby())
                return;

            __state = __instance.jumpForceOverTime;
            __instance.jumpForceOverTime = __state * mul;
        }

        private static void Postfix(PlayerController __instance, float __state)
        {
            if (__state >= 0f && __instance != null)
                __instance.jumpForceOverTime = __state;
        }
    }

    // ------------------------------------------------------------------
    // 2. Lobby: Rescate de objetos caidos via ItemKillbox -> Dron de la tienda
    // ------------------------------------------------------------------

    internal static class LobbyDroneRescue
    {
        private static readonly FieldInfo? PickupsListField = AccessTools.Field(typeof(PickupHandler), "m_pickup");
        private static readonly FieldInfo? PickupItemIdField = AccessTools.Field(typeof(Pickup), "m_itemID");
        private static readonly AccessTools.FieldRef<Pickup, ItemInstanceData?> PickupDataRef =
            AccessTools.FieldRefAccess<Pickup, ItemInstanceData?>("instanceData");
        private static readonly FieldInfo? PickupViewField = AccessTools.Field(typeof(Pickup), "m_photonView");
        private static readonly FieldInfo? ShopViewField = AccessTools.Field(typeof(ShopHandler), "m_PhotonView");

        private static readonly HashSet<int> RescuedInstanceIds = new HashSet<int>();
        private static readonly Dictionary<byte, Queue<ItemInstanceData>> PendingRescuedData =
            new Dictionary<byte, Queue<ItemInstanceData>>();
        private static float _nextCheckTime;

        internal static bool InDroneBoxSpawn;

        public static void OnSceneLoaded()
        {
            RescuedInstanceIds.Clear();
            PendingRescuedData.Clear();
            InDroneBoxSpawn = false;
            _nextCheckTime = Time.unscaledTime + 2f;
        }

        internal static void EnqueueDroneItemData(byte itemId, ItemInstanceData data)
        {
            if (data == null) return;
            if (!PendingRescuedData.TryGetValue(itemId, out Queue<ItemInstanceData> q))
            {
                q = new Queue<ItemInstanceData>();
                PendingRescuedData[itemId] = q;
            }
            q.Enqueue(data);
        }

        internal static bool TryDispatchDrone(byte[] itemIds)
        {
            if (itemIds == null || itemIds.Length == 0 || !PhotonNetwork.IsMasterClient || !PhotonNetwork.InRoom)
                return false;

            ShopHandler? shop = ShopHandler.Instance;
            PhotonView? shopView = shop != null
                ? (ShopViewField?.GetValue(shop) as PhotonView ?? shop.GetComponent<PhotonView>())
                : null;
            if (shopView == null)
                return false;

            shopView.RPC("RPCA_SpawnDrone", RpcTarget.All, new object[] { itemIds });
            return true;
        }

        internal static bool TryDequeueRescuedData(byte itemId, out ItemInstanceData? saved)
        {
            if (PendingRescuedData.TryGetValue(itemId, out Queue<ItemInstanceData> q) && q.Count > 0)
            {
                saved = q.Dequeue();
                return saved != null;
            }
            saved = null;
            return false;
        }

        /// <summary>Intenta rescatar un Pickup caido borrandolo y despachando el dron de la tienda (preservando sus datos/clips/bateria).</summary>
        public static bool TryRescueWithDrone(Pickup p, string reason)
        {
            if (p == null || ModConfig.LobbyDroneRescue == null || !ModConfig.LobbyDroneRescue.Value)
                return false;
            if (!LobbyHelper.IsInSurfaceLobby() || !PhotonNetwork.InRoom)
                return false;

            // Los clientes no-host simplemente cancelan el teletransporte local y esperan el RPC del dron del Host.
            if (!PhotonNetwork.IsMasterClient)
                return true;

            ShopHandler? shop = ShopHandler.Instance;
            PhotonView? shopView = shop != null
                ? (ShopViewField?.GetValue(shop) as PhotonView ?? shop.GetComponent<PhotonView>())
                : null;
            if (shopView == null)
                return false;

            int instId = p.GetInstanceID();
            if (!RescuedInstanceIds.Add(instId))
                return true;

            byte itemId = PickupItemIdField?.GetValue(p) is byte b ? b : (byte)0;
            if (!ItemDatabase.TryGetItemFromID(itemId, out Item item) || item == null)
            {
                if (p.itemInstance != null && p.itemInstance.item != null)
                {
                    itemId = p.itemInstance.item.id;
                    ItemDatabase.TryGetItemFromID(itemId, out item);
                }
            }
            if (item == null)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"[Lobby Drone Rescue] No se pudo resolver Item para Pickup '{p.name}' (id={itemId}).");
                return false;
            }

            try
            {
                // Preserva ItemInstanceData original (clips grabados en la camara, bateria de linterna, etc.)
                ItemInstanceData? savedData = PickupDataRef(p);
                if (savedData != null)
                {
                    if (!PendingRescuedData.TryGetValue(itemId, out Queue<ItemInstanceData> q))
                    {
                        q = new Queue<ItemInstanceData>();
                        PendingRescuedData[itemId] = q;
                    }
                    q.Enqueue(savedData);
                }

                PhotonView? pv = PickupViewField?.GetValue(p) as PhotonView ?? p.GetComponent<PhotonView>();
                if (pv != null)
                    pv.RPC("RPC_Remove", RpcTarget.All);
                else
                    UnityEngine.Object.Destroy(p.gameObject);

                shopView.RPC("RPCA_SpawnDrone", RpcTarget.All, new object[] { new byte[] { itemId } });
                NativeOptionsAudioVideoPlugin.Log.LogInfo($"[Lobby Drone Rescue] '{item.name}' rescatado ({reason}). Dron de tienda despachado!");
                return true;
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"LobbyDroneRescue: {ex.Message}");
                return false;
            }
        }

        public static void Tick()
        {
            if (ModConfig.LobbyDroneRescue == null || !ModConfig.LobbyDroneRescue.Value)
                return;
            if (Time.unscaledTime < _nextCheckTime)
                return;
            _nextCheckTime = Time.unscaledTime + 0.5f;

            if (!LobbyHelper.IsInSurfaceLobby() || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient)
                return;

            PickupHandler? handler = PickupHandler.Instance;
            if (handler == null) return;
            if (!(PickupsListField?.GetValue(handler) is List<Pickup> pickups) || pickups.Count == 0)
                return;

            // Respaldo amplio por si la camara o cualquier objeto cae en un barranco/fuera de la isla sin tocar ItemKillbox
            for (int i = pickups.Count - 1; i >= 0; i--)
            {
                Pickup p = pickups[i];
                if (p == null) continue;

                Vector3 pos = p.transform.position;
                float horizSqr = pos.x * pos.x + pos.z * pos.z;
                if (pos.y < -10f || horizSqr > 5625f)
                    TryRescueWithDrone(p, $"y={pos.y:0.0}");
            }
        }
    }

    [HarmonyPatch(typeof(DroneBox), "Spawn")]
    internal static class DroneBoxSpawnPreserveDataPatch
    {
        private static void Prefix() => LobbyDroneRescue.InDroneBoxSpawn = true;
        private static void Finalizer() => LobbyDroneRescue.InDroneBoxSpawn = false;
    }

    [HarmonyPatch(typeof(PickupHandler), nameof(PickupHandler.CreatePickup),
        new[] { typeof(byte), typeof(ItemInstanceData), typeof(Vector3), typeof(Quaternion), typeof(Vector3), typeof(Vector3) })]
    internal static class PickupHandlerPreserveRescuedDataPatch
    {
        private static void Prefix(byte itemID, ref ItemInstanceData data)
        {
            if (LobbyDroneRescue.InDroneBoxSpawn &&
                LobbyDroneRescue.TryDequeueRescuedData(itemID, out ItemInstanceData? saved) &&
                saved != null)
            {
                data = saved;
            }
        }
    }

    [HarmonyPatch(typeof(ItemKillbox), "OnTriggerEnter")]
    internal static class ItemKillboxDroneRescuePatch
    {
        private static bool Prefix(Collider other)
        {
            if (other == null || ModConfig.LobbyDroneRescue == null || !ModConfig.LobbyDroneRescue.Value)
                return true;
            if (!LobbyHelper.IsInSurfaceLobby())
                return true;

            Pickup? p = other.GetComponent<Pickup>() ?? other.GetComponentInParent<Pickup>();
            if (p == null)
                return true;

            // Si lo rescatamos con el dron, cancelamos el teletransporte instantaneo vanilla
            return !LobbyDroneRescue.TryRescueWithDrone(p, "ItemKillbox");
        }
    }

    /// <summary>
    /// Intercepta el teletransporte vanilla de VideoCamera a CameraRespawnPoint (mesa de la casa)
    /// cuando cae del mapa en el lobby, para que la entregue el dron de la tienda con sus clips intactos.
    /// </summary>
    [HarmonyPatch(typeof(VideoCamera), "FixedUpdate")]
    internal static class VideoCameraLobbyDroneRescuePatch
    {
        private static bool Prefix(VideoCamera __instance)
        {
            if (__instance == null || __instance.isHeld)
                return true;
            if (ModConfig.LobbyDroneRescue == null || !ModConfig.LobbyDroneRescue.Value)
                return true;
            if (!PhotonNetwork.IsMasterClient || !LobbyHelper.IsInSurfaceLobby())
                return true;

            if (__instance.transform.position.y < -10f)
            {
                Pickup? p = __instance.GetComponentInParent<Pickup>() ?? __instance.GetComponent<Pickup>();
                if (p != null && LobbyDroneRescue.TryRescueWithDrone(p, "CameraFall"))
                    return false;
            }
            return true;
        }
    }

    // ------------------------------------------------------------------
    // 3. Mouse Wheel Hotbar Switch (usa RPC_SelectSlot + pausa con Camara / Soundboard)
    // ------------------------------------------------------------------

    [HarmonyPatch(typeof(PlayerItems), "Update")]
    internal static class MouseWheelHotbarPatch
    {
        private static readonly AccessTools.FieldRef<PlayerItems, Player?> PlayerRef =
            AccessTools.FieldRefAccess<PlayerItems, Player?>("player");
        private static int _cachedItemId;
        private static bool _cachedItemBlocksScroll;

        internal static void OnSceneLoaded()
        {
            _cachedItemId = 0;
            _cachedItemBlocksScroll = false;
        }

        private static void Postfix(PlayerItems __instance)
        {
            if (ModConfig.MouseWheelHotbar == null || !ModConfig.MouseWheelHotbar.Value || __instance == null)
                return;

            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) < 0.05f)
                return;

            Player? player = PlayerRef(__instance);
            if (player == null || !player.IsLocal || player.HasLockedInput() || Cursor.visible)
                return;
            if (player.data == null || !player.data.physicsAreReady || player.refs == null || player.refs.view == null)
                return;

            // Compara por InstanceID (int) para evitar el bug de Unity fake-null cuando un item (ej. Camara) se destruye
            ItemInstance? current = player.data.currentItem;
            int curId = current != null ? current.GetInstanceID() : 0;
            if (curId != _cachedItemId)
            {
                _cachedItemId = curId;
                _cachedItemBlocksScroll = current != null &&
                    (current.GetComponentInChildren<VideoCamera>(true) != null ||
                     current.GetComponentInChildren<SoundPlayerItem>(true) != null);
            }
            if (_cachedItemBlocksScroll)
                return;

            int curSlot = player.data.selectedItemSlot;
            int dir = scroll > 0f ? -1 : 1;
            int nextSlot = (curSlot + dir + 3) % 3;
            player.refs.view.RPC("RPC_SelectSlot", RpcTarget.All, nextSlot);
        }
    }

    // ------------------------------------------------------------------
    // 4. Custom Field of View + compensacion exacta en Z sobre CurvedUI (HelmetUI)
    //    HelmetUI usa CurvedUISettings + CurvedUIVertexEffect + CurvedUITMP sobre un Canvas
    //    ScreenSpaceCamera. Unity escala el Canvas por s = 2*d*tan(FOV/2)/H; al escalar en
    //    CurvedUIVertexEffect.CurveVertex solo el eje Z en espacio del Canvas por
    //    1/k = tan(baseFOV/2)/tan(FOV/2) y refrescar CurvedUITMP cuando cambia lossyScale.y:
    //      - Todas las barras (fill + borde), iconos, curvas del visor y textos TMP quedan
    //        100% alineados y proyectados en los mismos pixeles exactos que en 70° FOV.
    //      - TextMeshPro re-calcula uv2.y con el lossyScale actual -> nitidez SDF 100% intacta.
    //      - Sin wrappers en la jerarquia, sin segunda camara URP y 0 costo en frames estables.
    // ------------------------------------------------------------------

    [HarmonyPatch(typeof(MainCamera), "GetFov")]
    internal static class CustomFovPatch
    {
        private static readonly AccessTools.FieldRef<MainCamera, float> BaseFovRef =
            AccessTools.FieldRefAccess<MainCamera, float>("baseFOV");

        internal static float GetBaseFov(MainCamera cam)
        {
            float bf = BaseFovRef(cam);
            return bf > 1f ? bf : 70f;
        }

        private static void Postfix(MainCamera __instance, ref float __result)
        {
            if (ModConfig.CustomFov == null || __instance == null)
                return;

            // No alterar el FOV en el Menu Principal (sin jugador): el terreno del menu
            // esta modelado para 70° y con FOV alto se ve el vacio debajo de la colina.
            if (Player.localPlayer == null)
                return;

            float baseFov = GetBaseFov(__instance);
            float desired = ModConfig.CustomFov.Value;
            if (Mathf.Abs(desired - baseFov) < 0.25f)
                return;

            float ratio = __result / baseFov;
            __result = Mathf.Clamp(desired * ratio, 25f, 125f);
        }
    }

    [HarmonyPatch(typeof(CurvedUIVertexEffect), "CurveVertex")]
    internal static class CurvedUiFovZPatch
    {
        private static readonly AccessTools.FieldRef<CurvedUIVertexEffect, CurvedUISettings?> SettingsRef =
            AccessTools.FieldRefAccess<CurvedUIVertexEffect, CurvedUISettings?>("mySettings");
        private static readonly AccessTools.FieldRef<CurvedUIVertexEffect, Matrix4x4> CanvasToLocalRef =
            AccessTools.FieldRefAccess<CurvedUIVertexEffect, Matrix4x4>("CanvasToLocal");
        private static readonly AccessTools.FieldRef<CurvedUIVertexEffect, Matrix4x4> CanvasToWorldRef =
            AccessTools.FieldRefAccess<CurvedUIVertexEffect, Matrix4x4>("CanvasToWorld");
        private static readonly AccessTools.FieldRef<CurvedUIVertexEffect, Matrix4x4> MyToWorldRef =
            AccessTools.FieldRefAccess<CurvedUIVertexEffect, Matrix4x4>("MyToWorld");
        private static readonly AccessTools.FieldRef<CurvedUIVertexEffect, Matrix4x4> MyToLocalRef =
            AccessTools.FieldRefAccess<CurvedUIVertexEffect, Matrix4x4>("MyToLocal");

        private static void Postfix(CurvedUIVertexEffect __instance, ref UIVertex __result)
        {
            float zScale = HudFovScalePatch.CurrentZScale;
            if (Mathf.Abs(zScale - 1f) < 0.0005f || __instance == null)
                return;

            CurvedUISettings? settings = SettingsRef(__instance);
            if (!HudFovScalePatch.IsTrackedHelmetSettings(settings))
                return;

            // Convierte el vertice ya curvado de espacio local del Graphic -> espacio del Canvas,
            // compensa Z por 1/k y lo devuelve al espacio local del Graphic.
            Vector3 cPos = CanvasToLocalRef(__instance).MultiplyPoint3x4(
                MyToWorldRef(__instance).MultiplyPoint3x4(__result.position));
            cPos.z *= zScale;
            __result.position = MyToLocalRef(__instance).MultiplyPoint3x4(
                CanvasToWorldRef(__instance).MultiplyPoint3x4(cPos));
        }
    }

    [HarmonyPatch(typeof(MainCamera), "Update")]
    internal static class HudFovScalePatch
    {
        private static readonly AccessTools.FieldRef<CurvedUIVertexEffect, Graphic?> MyGraphicRef =
            AccessTools.FieldRefAccess<CurvedUIVertexEffect, Graphic?>("myGraphic");
        private static readonly AccessTools.FieldRef<CurvedUITMP, bool> TmpDirtyRef =
            AccessTools.FieldRefAccess<CurvedUITMP, bool>("Dirty");
        private static readonly Action<CurvedUITMP, bool, bool>? TryUpdateCurvedTmp =
            CreateTryUpdateCurvedTmpDelegate();

        private static Action<CurvedUITMP, bool, bool>? CreateTryUpdateCurvedTmpDelegate()
        {
            MethodInfo? m = AccessTools.Method(typeof(CurvedUITMP), "TryUpdateCurvedTextMesh", new[] { typeof(bool), typeof(bool) });
            return m != null ? AccessTools.MethodDelegate<Action<CurvedUITMP, bool, bool>>(m) : null;
        }

        internal static float CurrentZScale = 1f;

        private static UserInterface? _trackedUi;
        private static readonly List<CurvedUISettings> HelmetCurvedSettings = new List<CurvedUISettings>(2);
        private static readonly List<CurvedUIVertexEffect> CachedEffects = new List<CurvedUIVertexEffect>(48);
        private static readonly List<CurvedUITMP> CachedTmps = new List<CurvedUITMP>(24);
        private static float _lastRebuiltZ = 1f;
        private static float _lastCanvasScaleY = -1f;
        private static float _prevTargetZ = 1f;

        internal static void OnSceneLoaded()
        {
            _trackedUi = null;
            HelmetCurvedSettings.Clear();
            CachedEffects.Clear();
            CachedTmps.Clear();
            CurrentZScale = 1f;
            _lastRebuiltZ = 1f;
            _lastCanvasScaleY = -1f;
            _prevTargetZ = 1f;
        }

        internal static void InvalidateCache()
        {
            _trackedUi = null;
            _lastRebuiltZ = -1f;
        }

        internal static void RefreshCurvedTmp(CurvedUITMP? ctmp)
        {
            if (ctmp == null) return;
            try
            {
                TmpDirtyRef(ctmp) = true;
                TryUpdateCurvedTmp?.Invoke(ctmp, true, true);
            }
            catch { }
        }

        internal static bool IsTrackedHelmetSettings(CurvedUISettings? settings)
        {
            if (settings == null) return false;
            for (int i = 0; i < HelmetCurvedSettings.Count; i++)
            {
                if (HelmetCurvedSettings[i] == settings)
                    return true;
            }
            return false;
        }

        private static void CacheHelmetCurvedSettings(UserInterface ui)
        {
            _trackedUi = ui;
            HelmetCurvedSettings.Clear();
            CachedEffects.Clear();
            CachedTmps.Clear();
            CurrentZScale = 1f;
            _lastRebuiltZ = 1f;
            _lastCanvasScaleY = -1f;
            _prevTargetZ = 1f;

            CurvedUISettings[] found = ui.GetComponentsInChildren<CurvedUISettings>(true);
            for (int i = 0; i < found.Length; i++)
            {
                CurvedUISettings s = found[i];
                if (s == null) continue;
                Canvas? c = s.GetComponent<Canvas>();
                if (c != null && c.renderMode == RenderMode.ScreenSpaceCamera)
                {
                    HelmetCurvedSettings.Add(s);
                    CachedEffects.AddRange(s.GetComponentsInChildren<CurvedUIVertexEffect>(true));
                    CachedTmps.AddRange(s.GetComponentsInChildren<CurvedUITMP>(true));
                }
            }
        }

        private static void RebuildCurvedHud(bool rebuildTmp)
        {
            for (int i = 0; i < CachedEffects.Count; i++)
            {
                CurvedUIVertexEffect ve = CachedEffects[i];
                if (ve == null) continue;
                ve.CurvingRequired = true;
                Graphic? g = MyGraphicRef(ve);
                if (g != null && g.isActiveAndEnabled)
                    g.SetVerticesDirty();
            }

            if (rebuildTmp)
            {
                for (int i = 0; i < CachedTmps.Count; i++)
                {
                    CurvedUITMP ct = CachedTmps[i];
                    if (ct == null) continue;
                    if (ct.isActiveAndEnabled && TryUpdateCurvedTmp != null)
                        TryUpdateCurvedTmp(ct, true, true);
                    else
                        TmpDirtyRef(ct) = true;
                }
            }
        }

        private static void Postfix(MainCamera __instance)
        {
            if (__instance == null || __instance.Cam == null)
                return;

            UserInterface? ui = UserInterface.Instance;
            if (ui == null)
                return;

            if (_trackedUi != ui)
                CacheHelmetCurvedSettings(ui);

            if (HelmetCurvedSettings.Count == 0)
                return;

            float baseFov = CustomFovPatch.GetBaseFov(__instance);
            float desired = ModConfig.CustomFov != null ? ModConfig.CustomFov.Value : baseFov;
            float targetZ = 1f;

            if (Mathf.Abs(desired - baseFov) >= 0.25f)
            {
                float curFov = Mathf.Clamp(__instance.Cam.fieldOfView, 15f, 150f);
                float tanBase = Mathf.Tan(baseFov * 0.5f * Mathf.Deg2Rad);
                float tanCur = Mathf.Tan(curFov * 0.5f * Mathf.Deg2Rad);
                if (tanCur > 0.001f)
                    targetZ = Mathf.Clamp(tanBase / tanCur, 0.05f, 4f);
            }

            CurrentZScale = targetZ;

            CurvedUISettings primary = HelmetCurvedSettings[0];
            float curScaleY = primary != null ? primary.transform.lossyScale.y : 0f;

            bool zBigDelta = Mathf.Abs(targetZ - _lastRebuiltZ) > 0.002f;
            bool zSettled = Mathf.Abs(targetZ - _lastRebuiltZ) > 0.0001f && Mathf.Abs(targetZ - _prevTargetZ) < 0.0001f;
            bool scaleChanged = _lastCanvasScaleY > 0f && Mathf.Abs(curScaleY - _lastCanvasScaleY) > 0.000005f;

            _prevTargetZ = targetZ;

            if (_lastCanvasScaleY <= 0f)
                _lastCanvasScaleY = curScaleY;

            if (zBigDelta || zSettled || scaleChanged)
            {
                _lastRebuiltZ = targetZ;
                _lastCanvasScaleY = curScaleY;
                RebuildCurvedHud(rebuildTmp: true);
            }
        }
    }

    // ------------------------------------------------------------------
    // 5. Recuperar TODAS las camaras perdidas con video en la campana el ultimo dia de cuota
    // ------------------------------------------------------------------

    [HarmonyPatch(typeof(ExtractVideoMachine), "StartExtract")]
    internal static class TrackExtractedVideosPatch
    {
        private static void Postfix(VideoHandle tVideoID)
        {
            RecoverCameraLastDayPatch.MarkVideoExtracted(tVideoID.id);
        }
    }

    [HarmonyPatch(typeof(SurfaceNetworkHandler), "CheckIfCameraIsPresent")]
    internal static class RecoverCameraLastDayPatch
    {
        private static readonly FieldInfo? CamSpawnerField = AccessTools.Field(typeof(SurfaceNetworkHandler), "m_VideoCameraSpawner");
        private static readonly AccessTools.FieldRef<DivingBell, Transform?> BellItemSpawnsRef =
            AccessTools.FieldRefAccess<DivingBell, Transform?>("itemSpawns");
        private static readonly AccessTools.FieldRef<PersistentObjectsHolder, List<PersistentObjectInfo>?> PersistentListRef =
            AccessTools.FieldRefAccess<PersistentObjectsHolder, List<PersistentObjectInfo>?>("m_PersistentObjects");
        private static readonly AccessTools.FieldRef<PickupHandler, List<Pickup>?> PickupsListRef =
            AccessTools.FieldRefAccess<PickupHandler, List<Pickup>?>("m_pickup");
        private static readonly AccessTools.FieldRef<Pickup, ItemInstanceData?> PickupDataRef =
            AccessTools.FieldRefAccess<Pickup, ItemInstanceData?>("instanceData");

        private static int _lastRecoveredDay = -1;

        /// <summary>Videos recuperados en el ultimo dia que no deben sumar puntos a la cuota (solo ver/guardar).</summary>
        internal static readonly HashSet<Guid> RecoveredVideoIds = new HashSet<Guid>();

        /// <summary>Videos que ya fueron extraidos o vistos en la TV (para no re-spawnearlos si ya se usaron).</summary>
        internal static readonly HashSet<Guid> ExtractedVideoIds = new HashSet<Guid>();

        private struct CameraRecoveryCandidate
        {
            public VideoHandle VideoId;
            public float TimeLeft;
            public float MaxTime;
            public DateTime LastModified;
        }

        internal static void MarkVideoExtracted(Guid videoId)
        {
            if (videoId != Guid.Empty)
                ExtractedVideoIds.Add(videoId);
        }

        internal static void Reset()
        {
            _lastRecoveredDay = -1;
            RecoveredVideoIds.Clear();
            ExtractedVideoIds.Clear();
        }

        private static void Postfix(SurfaceNetworkHandler __instance, bool includeBrokencamera, ref bool __result)
        {
            if (__instance == null)
                return;
            if (ModConfig.RecoverCameraLastDay == null || !ModConfig.RecoverCameraLastDay.Value)
                return;
            if (!PhotonNetwork.IsMasterClient)
                return;

            // CRITICO: Solo recuperar al volver de una expedicion (Evening + includeBrokencamera=true).
            // Nunca interferir con Morning / nuevo dia para que el juego spawnee la camara nueva 100% en la puerta.
            if (TimeOfDayHandler.TimeOfDay != TimeOfDay.Evening || !includeBrokencamera)
                return;

            RoomStatsHolder? stats = SurfaceNetworkHandler.RoomStats;
            if (stats == null || !stats.IsQuotaDay)
                return;

            if (_lastRecoveredDay == stats.CurrentDay)
                return;

            try
            {
                PickupSpawner? spawner = CamSpawnerField?.GetValue(__instance) as PickupSpawner;
                if (spawner == null || spawner.ItemToSpawn == null)
                    return;

                // 1) Recopilar los VideoIDs que YA estan presentes en Surface (inventarios o suelo/campana)
                //    para no duplicar ninguna camara que si hayan traido de vuelta.
                var presentVideoIds = CollectSurfaceCameraVideoIds();
                var seenVideoIds = new HashSet<Guid>(presentVideoIds);
                var toRecover = new List<CameraRecoveryCandidate>(3);

                // 2) Fuente principal: camaras perdidas guardadas en PersistentObjectsHolder.m_PersistentObjects
                //    (conservan su VideoInfoEntry real: videoID, timeLeft y maxTime exactos de los dias 1, 2 y 3).
                PersistentObjectsHolder? holder = PersistentObjectsHolder.Instance;
                List<PersistentObjectInfo>? persistent = holder != null ? PersistentListRef(holder) : null;
                if (persistent != null && persistent.Count > 0)
                {
                    for (int i = persistent.Count - 1; i >= 0; i--)
                    {
                        PersistentObjectInfo info = persistent[i];
                        if (info.Item == null || info.Item.itemType != Item.ItemType.Camera || info.InstanceData == null)
                            continue;
                        if (!info.InstanceData.TryGetEntry(out VideoInfoEntry vInfo) || vInfo == null)
                            continue;
                        if (vInfo.videoID.id == Guid.Empty)
                            continue;
                        if (ExtractedVideoIds.Contains(vInfo.videoID.id) || !seenVideoIds.Add(vInfo.videoID.id))
                            continue;
                        if (!RecordingsHandler.TryGetRecording(vInfo.videoID, out CameraRecording rec) || rec == null || rec.ClipCount <= 0)
                            continue;

                        float maxT = vInfo.maxTime > 1f ? vInfo.maxTime : 90f;
                        float leftT = Mathf.Clamp(vInfo.timeLeft, 0f, maxT);
                        toRecover.Add(new CameraRecoveryCandidate
                        {
                            VideoId = vInfo.videoID,
                            TimeLeft = leftT,
                            MaxTime = maxT,
                            LastModified = rec.LastModified
                        });

                        // Sacarla de m_PersistentObjects para que no quede duplicada si se vuelve al mismo mapa
                        persistent.RemoveAt(i);
                    }
                }

                // 3) Respaldo: grabaciones con clips en RecordingsHandler que nunca fueron extraidas ni traidas
                //    (por ejemplo, si una camara cayo al vacio en el Old World y no quedo en m_PersistentObjects).
                var allRecs = RecordingsHandler.GetRecordings();
                if (allRecs != null && allRecs.Count > 0)
                {
                    var extras = new List<CameraRecording>(allRecs.Count);
                    foreach (var kv in allRecs)
                    {
                        CameraRecording? rec = kv.Value;
                        if (rec == null || rec.ClipCount <= 0 || rec.videoHandle.id == Guid.Empty)
                            continue;
                        if (ExtractedVideoIds.Contains(rec.videoHandle.id) || seenVideoIds.Contains(rec.videoHandle.id))
                            continue;
                        extras.Add(rec);
                    }

                    // Mas recientes primero, hasta completar un maximo de 3 camaras de la cuota
                    extras.Sort((a, b) => b.LastModified.CompareTo(a.LastModified));
                    for (int i = 0; i < extras.Count && toRecover.Count < 3; i++)
                    {
                        CameraRecording rec = extras[i];
                        if (!seenVideoIds.Add(rec.videoHandle.id))
                            continue;

                        float estLeft = Mathf.Clamp(90f - rec.ClipCount * 10f, 10f, 82f);
                        toRecover.Add(new CameraRecoveryCandidate
                        {
                            VideoId = rec.videoHandle,
                            TimeLeft = estLeft,
                            MaxTime = 90f,
                            LastModified = rec.LastModified
                        });
                    }
                }

                if (toRecover.Count == 0)
                    return;

                // Limitar a 3 camaras por cuota (las 3 mas recientes)
                if (toRecover.Count > 3)
                {
                    toRecover.Sort((a, b) => b.LastModified.CompareTo(a.LastModified));
                    toRecover.RemoveRange(3, toRecover.Count - 3);
                }

                _lastRecoveredDay = stats.CurrentDay;

                for (int i = 0; i < toRecover.Count; i++)
                    RecoveredVideoIds.Add(toRecover[i].VideoId.id);

                // Indicar al juego que SI hay camara para que no dispare Game Over inmediato ni reinicie upgrades
                __result = true;

                // Spawnear las 1..3 camaras dentro de la campana con un breve delay (igual que vanilla SpawnObjectsDelayed)
                // para que el piso y colisionadores de la campana esten 100% inicializados.
                __instance.StartCoroutine(SpawnRecoveredCamerasRoutine(spawner.ItemToSpawn.id, toRecover, stats.CurrentDay));
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"RecoverCameraLastDayPatch: {ex.Message}");
            }
        }

        private static HashSet<Guid> CollectSurfaceCameraVideoIds()
        {
            var ids = new HashSet<Guid>();
            try
            {
                if (PhotonNetwork.PlayerList != null)
                {
                    foreach (Photon.Realtime.Player p in PhotonNetwork.PlayerList)
                    {
                        if (p == null || !GlobalPlayerData.TryGetPlayerData(p, out GlobalPlayerData gpd) || gpd == null || gpd.inventory == null)
                            continue;
                        var items = gpd.inventory.GetItems();
                        if (items == null) continue;
                        for (int i = 0; i < items.Count; i++)
                        {
                            ItemDescriptor desc = items[i];
                            if (desc.item != null && desc.item.itemType == Item.ItemType.Camera &&
                                desc.data != null && desc.data.TryGetEntry(out VideoInfoEntry vInfo) &&
                                vInfo != null && vInfo.videoID.id != Guid.Empty)
                            {
                                ids.Add(vInfo.videoID.id);
                            }
                        }
                    }
                }

                PickupHandler? ph = PickupHandler.Instance;
                List<Pickup>? pickups = ph != null ? PickupsListRef(ph) : null;
                if (pickups != null)
                {
                    for (int i = 0; i < pickups.Count; i++)
                    {
                        Pickup p = pickups[i];
                        if (p == null || p.itemInstance == null || p.itemInstance.item == null ||
                            p.itemInstance.item.itemType != Item.ItemType.Camera)
                            continue;
                        ItemInstanceData? data = PickupDataRef(p);
                        if (data != null && data.TryGetEntry(out VideoInfoEntry vInfo) &&
                            vInfo != null && vInfo.videoID.id != Guid.Empty)
                        {
                            ids.Add(vInfo.videoID.id);
                        }
                    }
                }
            }
            catch { }
            return ids;
        }

        private static System.Collections.IEnumerator SpawnRecoveredCamerasRoutine(
            byte cameraItemId, List<CameraRecoveryCandidate> candidates, int day)
        {
            // Esperar brevemente a que ShopHandler y la campana terminen de inicializar en SurfaceScene
            float wait = 0f;
            while (wait < 2.5f && (ShopHandler.Instance == null || !LobbyHelper.IsInSurfaceLobby()))
            {
                yield return new WaitForSeconds(0.25f);
                wait += 0.25f;
            }
            yield return new WaitForSeconds(0.55f);

            if (!PhotonNetwork.IsMasterClient || !LobbyHelper.IsInSurfaceLobby())
                yield break;

            int count = candidates.Count;
            var builtData = new List<ItemInstanceData>(count);
            var droneItemIds = new byte[count];

            for (int i = 0; i < count; i++)
            {
                CameraRecoveryCandidate c = candidates[i];
                var data = new ItemInstanceData(Guid.NewGuid());
                var vInfo = new VideoInfoEntry
                {
                    videoID = c.VideoId,
                    maxTime = c.MaxTime,
                    timeLeft = c.TimeLeft,
                    isRecording = false
                };
                data.AddDataEntry(vInfo);
                vInfo.SetDirty();
                builtData.Add(data);
                droneItemIds[i] = cameraItemId;
            }

            // Opcion preferida: entregar TODAS las camaras recuperadas en una caja del dron de la tienda
            // (cero riesgo de trabarse con el spawn de jugadores ni con el piso de la campana).
            bool deliveredByDrone = false;
            try
            {
                if (ShopHandler.Instance != null)
                {
                    for (int i = 0; i < builtData.Count; i++)
                        LobbyDroneRescue.EnqueueDroneItemData(cameraItemId, builtData[i]);

                    deliveredByDrone = LobbyDroneRescue.TryDispatchDrone(droneItemIds);
                    if (deliveredByDrone)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            CameraRecoveryCandidate c = candidates[i];
                            NativeOptionsAudioVideoPlugin.Log.LogInfo(
                                $"[Last Day Camera Recovery] Camara {i + 1}/{count} despachada por Dron de Tienda | videoID={c.VideoId.id} | filmLeft={c.TimeLeft:0.0}/{c.MaxTime:0.0}");
                        }
                    }
                    else
                    {
                        // Limpiar cola si no se pudo despachar el dron
                        for (int i = 0; i < builtData.Count; i++)
                            LobbyDroneRescue.TryDequeueRescuedData(cameraItemId, out _);
                    }
                }
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"RecoverCameraLastDay Drone dispatch: {ex.Message}");
                deliveredByDrone = false;
            }

            int spawned = deliveredByDrone ? count : 0;

            // Respaldo seguro en la campana (bien elevado a +0.75m del piso) si el dron no estuviera disponible
            if (!deliveredByDrone)
            {
                DivingBell? bell = UnityEngine.Object.FindFirstObjectByType<DivingBell>(FindObjectsInactive.Include);
                Transform? bellSpawn = bell != null ? BellItemSpawnsRef(bell) : null;

                Vector3 basePos;
                Vector3 rightAxis;
                if (bellSpawn != null)
                {
                    basePos = bellSpawn.position + Vector3.up * 0.75f;
                    rightAxis = bellSpawn.right;
                }
                else if (bell != null)
                {
                    basePos = bell.transform.position + Vector3.up * 1.2f;
                    rightAxis = bell.transform.right;
                }
                else
                {
                    PickupSpawner? spawner = SurfaceNetworkHandler.Instance != null
                        ? CamSpawnerField?.GetValue(SurfaceNetworkHandler.Instance) as PickupSpawner
                        : null;
                    basePos = spawner != null ? spawner.transform.position + Vector3.up * 0.55f : new Vector3(0f, 1.8f, 0f);
                    rightAxis = Vector3.right;
                }

                rightAxis.y = 0f;
                if (rightAxis.sqrMagnitude < 0.001f) rightAxis = Vector3.right;
                rightAxis.Normalize();

                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        float spread = count == 1 ? 0f : (i - (count - 1) * 0.5f) * 0.36f;
                        Vector3 pos = basePos + rightAxis * spread + Vector3.up * (i * 0.12f);

                        Pickup? created = PickupHandler.CreatePickup(cameraItemId, builtData[i], pos, Quaternion.identity);
                        if (created != null && created.Rigidbody != null)
                        {
                            created.Rigidbody.position = pos;
                            created.Rigidbody.linearVelocity = Vector3.zero;
                            created.Rigidbody.angularVelocity = Vector3.zero;
                        }
                        spawned++;
                        NativeOptionsAudioVideoPlugin.Log.LogInfo(
                            $"[Last Day Camera Recovery] Camara {i + 1}/{count} spawneada en campana {pos} | videoID={candidates[i].VideoId.id}");
                    }
                    catch (Exception ex)
                    {
                        NativeOptionsAudioVideoPlugin.Log.LogWarning($"SpawnRecoveredCamerasRoutine[{i}]: {ex.Message}");
                    }
                }
            }

            if (spawned > 0)
            {
                bool countsScore = ModConfig.RecoverCameraCountsScore != null && ModConfig.RecoverCameraCountsScore.Value;
                bool givesMoney = ModConfig.RecoverCameraGivesMoney != null && ModConfig.RecoverCameraGivesMoney.Value;
                string plural = spawned == 1 ? "1 camera" : $"{spawned} cameras";
                string where = deliveredByDrone ? "delivery drone crate" : "diving bell";
                string rewardInfo = (countsScore, givesMoney) switch
                {
                    (true, true) => "counts score + money",
                    (true, false) => "counts score, no money",
                    (false, true) => "no score, gives money",
                    (false, false) => "watch/save only, no score/money"
                };
                string note = $"Last Day Recovery: {plural} arriving by {where} ({rewardInfo})";
                NativeOptionsAudioVideoPlugin.Log.LogInfo($"[Last Day Camera Recovery] {note} (Dia {day})");
                if (HelmetText.Instance != null)
                    HelmetText.Instance.SetHelmetText(note, 5.5f);
            }
        }
    }

    // ------------------------------------------------------------------
    // 6. Camara en Tercera Persona (suave, con colision de paredes y 0 GC)
    // ------------------------------------------------------------------

    internal static class ThirdPersonCamera
    {
        public static bool IsActive { get; private set; }

        private static float _currentDist;
        private static bool _savedMaskValid;
        private static Camera? _maskedCam;
        private static Player? _maskedPlayer;
        private static int _originalCullingMask;
        private static int _thirdPersonCullingMask;
        private static readonly RaycastHit[] HitBuffer = new RaycastHit[12];

        public static void SetActive(bool active)
        {
            if (IsActive == active) return;
            IsActive = active;
            if (!active)
            {
                _currentDist = 0f;
                RestoreCullingMask();
            }
        }

        public static void OnSceneLoaded()
        {
            IsActive = false;
            _currentDist = 0f;
            RestoreCullingMask();
        }

        public static void Tick()
        {
            if (ModConfig.ThirdPersonEnabled == null || !ModConfig.ThirdPersonEnabled.Value)
            {
                if (IsActive) SetActive(false);
                return;
            }

            KeyCode key = ModConfig.ThirdPersonKey != null ? ModConfig.ThirdPersonKey.Value : KeyCode.V;
            if (key == KeyCode.None || !Input.GetKeyDown(key))
                return;

            if (Cursor.visible || Spectate.spectating)
                return;

            Player? local = Player.localPlayer;
            if (local == null || local.data == null || local.data.dead || local.HasLockedInput())
                return;

            EventSystem? es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null)
            {
                GameObject sel = es.currentSelectedGameObject;
                if (sel.GetComponent<TMP_InputField>() != null || sel.GetComponent<InputField>() != null)
                    return;
            }

            SetActive(!IsActive);
        }

        private static void EnsureLocalHeadVisible(Camera cam, Player player)
        {
            if (_maskedCam != cam || _maskedPlayer != player)
            {
                RestoreCullingMask();
                _maskedCam = cam;
                _maskedPlayer = player;
                _originalCullingMask = cam.cullingMask;
                _savedMaskValid = true;

                int mask = _originalCullingMask;
                if (player.refs != null && player.refs.headPos != null)
                {
                    Renderer[] rends = player.refs.headPos.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < rends.Length; i++)
                    {
                        if (rends[i] != null)
                            mask |= (1 << rends[i].gameObject.layer);
                    }
                }
                _thirdPersonCullingMask = mask;
            }

            if (cam.cullingMask != _thirdPersonCullingMask)
                cam.cullingMask = _thirdPersonCullingMask;
        }

        private static void RestoreCullingMask()
        {
            if (_savedMaskValid && _maskedCam != null)
                _maskedCam.cullingMask = _originalCullingMask;
            _savedMaskValid = false;
            _maskedCam = null;
            _maskedPlayer = null;
        }

        internal static void ApplyLateUpdate(MainCameraMovement camMove)
        {
            if (!IsActive || camMove == null)
            {
                if (_savedMaskValid) RestoreCullingMask();
                return;
            }

            Player? player = Player.localPlayer;
            if (player == null || player.data == null || player.data.dead ||
                player.data.hookedIntoTerminal || Spectate.spectating ||
                ModConfig.ThirdPersonEnabled == null || !ModConfig.ThirdPersonEnabled.Value)
            {
                _currentDist = 0f;
                RestoreCullingMask();
                return;
            }

            Camera? cam = MainCamera.instance != null ? MainCamera.instance.Cam : null;
            if (cam != null)
                EnsureLocalHeadVisible(cam, player);

            Transform camTr = camMove.transform;
            Vector3 pivot = camTr.position + Vector3.up * 0.14f;
            Quaternion rot = camTr.rotation;
            float maxDist = ModConfig.ThirdPersonDistance != null
                ? Mathf.Clamp(ModConfig.ThirdPersonDistance.Value, 1.5f, 4.5f)
                : 2.6f;

            // Offset sobre el hombro derecho con leve altura para ver bien al personaje y lo que tenes adelante
            Vector3 desiredOffset = (rot * Vector3.back) * maxDist + (rot * Vector3.right) * 0.36f + Vector3.up * 0.16f;
            float desiredLen = desiredOffset.magnitude;
            Vector3 dir = desiredLen > 0.001f ? (desiredOffset / desiredLen) : (rot * Vector3.back);

            // SphereCastNonAlloc (0 GC) ignorando colliders propios del jugador local y triggers
            float safeDist = desiredLen;
            int hitCount = Physics.SphereCastNonAlloc(pivot, 0.18f, dir, HitBuffer, desiredLen, ~0, QueryTriggerInteraction.Ignore);
            Transform playerRoot = player.transform;
            for (int i = 0; i < hitCount; i++)
            {
                Collider? col = HitBuffer[i].collider;
                if (col == null) continue;
                if (col.transform.IsChildOf(playerRoot) || col.transform == playerRoot)
                    continue;
                float d = Mathf.Max(0.25f, HitBuffer[i].distance - 0.12f);
                if (d < safeDist)
                    safeDist = d;
            }

            // Acerca rapido si hay pared, aleja suave al salir a espacio abierto
            float speed = safeDist < _currentDist ? 22f : 10f;
            _currentDist = Mathf.Lerp(_currentDist, safeDist, Mathf.Clamp01(Time.deltaTime * speed));
            camTr.position = pivot + dir * _currentDist;
        }
    }

    [HarmonyPatch(typeof(MainCameraMovement), "LateUpdate")]
    internal static class MainCameraMovementThirdPersonPatch
    {
        private static void Postfix(MainCameraMovement __instance)
        {
            ThirdPersonCamera.ApplyLateUpdate(__instance);
        }
    }

    // -------------------------------------------------------------------------
    // Anti-clipping de items largos al equipar (evita que spawneen clavados en el piso
    // cuando la mano derecha esta baja al cambiar de slot)
    // -------------------------------------------------------------------------
    internal static class EquippedItemFloorGuard
    {
        private static readonly AccessTools.FieldRef<PlayerItems, Player?> ItemsPlayerRef =
            AccessTools.FieldRefAccess<PlayerItems, Player?>("player");
        private static readonly AccessTools.FieldRef<Bodypart, Rigidbody?> BodypartRigRef =
            AccessTools.FieldRefAccess<Bodypart, Rigidbody?>("rig");
        private static readonly AccessTools.FieldRef<ItemInstance, Rigidbody?> ItemRigRef =
            AccessTools.FieldRefAccess<ItemInstance, Rigidbody?>("rig");
        private static readonly Func<PlayerRagdoll, BodypartType, Bodypart?>? GetBodypartFn =
            BuildGetBodypartDelegate();

        private static Func<PlayerRagdoll, BodypartType, Bodypart?>? BuildGetBodypartDelegate()
        {
            var m = AccessTools.Method(typeof(PlayerRagdoll), "GetBodypart", new[] { typeof(BodypartType) });
            return m != null ? AccessTools.MethodDelegate<Func<PlayerRagdoll, BodypartType, Bodypart?>>(m) : null;
        }

        internal static bool IsLocalItems(PlayerItems? items)
        {
            if (items == null) return false;
            Player? p = ItemsPlayerRef(items);
            return p != null && p.IsLocal;
        }

        private static ItemInstance? _guardedItem;
        private static ItemInstance? _cachedItem;
        private static Collider[] _cachedSolidColliders = Array.Empty<Collider>();
        private static readonly List<Collider> DisabledColliders = new List<Collider>(8);
        private static float _guardFloorY;
        private static float _guardUntil;
        private static float _nextProbeTime;
        private static float _nextRescueAllowedTime;

        public static void OnSceneLoaded()
        {
            RestoreNow();
            _cachedItem = null;
            _cachedSolidColliders = Array.Empty<Collider>();
            _nextProbeTime = 0f;
            _nextRescueAllowedTime = 0f;
        }

        public static void OnUnequip()
        {
            RestoreNow();
            _cachedItem = null;
            _cachedSolidColliders = Array.Empty<Collider>();
        }

        private static Collider[] GetSolidColliders(ItemInstance current)
        {
            if (_cachedItem == current && _cachedSolidColliders != null)
                return _cachedSolidColliders;

            _cachedItem = current;
            Collider[] all = current.GetComponentsInChildren<Collider>(true);
            if (all == null || all.Length == 0)
            {
                _cachedSolidColliders = Array.Empty<Collider>();
                return _cachedSolidColliders;
            }

            var list = new List<Collider>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && !all[i].isTrigger)
                    list.Add(all[i]);
            }
            _cachedSolidColliders = list.ToArray();
            return _cachedSolidColliders;
        }

        private static Vector3 GetHorizontalForward(Player player)
        {
            Vector3 raw = MainCamera.instance != null
                ? MainCamera.instance.transform.forward
                : (player.refs != null && player.refs.headPos != null ? player.refs.headPos.forward : player.transform.forward);
            Vector3 flat = new Vector3(raw.x, 0f, raw.z);
            return flat.sqrMagnitude > 0.001f ? flat.normalized : Vector3.forward;
        }

        private static int _terrainPropMask = -1;
        private static int GetTerrainPropMask()
        {
            if (_terrainPropMask < 0)
                _terrainPropMask = HelperFunctions.GetMask(HelperFunctions.LayerType.TerrainProp);
            return _terrainPropMask;
        }

        private static bool TryGetFloorY(Player player, ItemInstance current, out float floorY)
        {
            int worldMask = GetTerrainPropMask();
            Vector3 playerProbe = ShoulderFlashlight.GetPlayerCenter(player) + Vector3.up * 0.55f;
            bool hitPlayer = Physics.Raycast(playerProbe, Vector3.down, out RaycastHit pHit, 3.5f, worldMask, QueryTriggerInteraction.Ignore);

            Vector3 itemProbe = current.transform.position + Vector3.up * 0.65f;
            bool hitItem = Physics.Raycast(itemProbe, Vector3.down, out RaycastHit iHit, 3.5f, worldMask, QueryTriggerInteraction.Ignore);

            if (hitPlayer && hitItem)
            {
                // Usar el piso mas alto (siempre que no sea un techo muy arriba del jugador)
                floorY = (iHit.point.y <= pHit.point.y + 0.65f) ? Mathf.Max(pHit.point.y, iHit.point.y) : pHit.point.y;
                return true;
            }
            if (hitPlayer)
            {
                floorY = pHit.point.y;
                return true;
            }
            if (hitItem)
            {
                floorY = iHit.point.y;
                return true;
            }

            floorY = 0f;
            return false;
        }

        private static float ComputeSafeForwardPush(Player player, Vector3 flatFwd, float desiredDist)
        {
            int worldMask = GetTerrainPropMask();
            Vector3 chest = ShoulderFlashlight.GetPlayerCenter(player) + Vector3.up * 0.25f;
            if (Physics.Raycast(chest, flatFwd, out RaycastHit wallHit, desiredDist + 0.35f, worldMask, QueryTriggerInteraction.Ignore))
                return Mathf.Max(0f, wallHit.distance - 0.35f);
            return desiredDist;
        }

        private static void PopItemOutOfFloor(Player player, ItemInstance current, Collider[] solidCols, float floorY, float minY, float graceSeconds, float desiredFwd)
        {
            Vector3 flatFwd = GetHorizontalForward(player);
            float fwdPush = ComputeSafeForwardPush(player, flatFwd, desiredFwd);
            float lift = Mathf.Clamp((floorY + 0.24f) - minY, 0.14f, 1.45f);

            // 1) Desactivar brevemente colliders solidos ANTES de mover para que PhysX libere de inmediato
            //    la punta enganchada debajo del piso (clave para Boom Mic y Shock Stick / Taser).
            _guardedItem = current;
            _guardFloorY = floorY;
            _guardUntil = Time.unscaledTime + graceSeconds;
            DisabledColliders.Clear();
            for (int i = 0; i < solidCols.Length; i++)
            {
                Collider c = solidCols[i];
                if (c != null && c.enabled && !c.isTrigger)
                {
                    c.enabled = false;
                    DisabledColliders.Add(c);
                }
            }

            // 2) Mover sincronizadamente Hand_R y el item ARRIBA y HACIA ADELANTE frente al jugador
            //    para que el objeto salga siempre para adelante y nunca quede doblado atras ni bajo el suelo.
            Bodypart? handR = (player.refs != null && player.refs.ragdoll != null && GetBodypartFn != null)
                ? GetBodypartFn(player.refs.ragdoll, BodypartType.Hand_R)
                : null;

            Vector3 delta = new Vector3(0f, lift, 0f) + flatFwd * fwdPush;
            Vector3 popVel = flatFwd * 1.7f + Vector3.up * 1.9f;

            if (handR != null)
            {
                handR.transform.position += delta;
                Rigidbody? handRig = BodypartRigRef(handR);
                if (handRig != null)
                {
                    handRig.position += delta;
                    Vector3 hv = handRig.linearVelocity;
                    handRig.linearVelocity = new Vector3(
                        hv.x * 0.25f + popVel.x,
                        Mathf.Max(hv.y, popVel.y),
                        hv.z * 0.25f + popVel.z);
                }
            }

            current.transform.position += delta;
            Rigidbody? itemRig = ItemRigRef(current);
            if (itemRig != null)
            {
                itemRig.position += delta;
                Vector3 iv = itemRig.linearVelocity;
                itemRig.linearVelocity = new Vector3(
                    iv.x * 0.25f + popVel.x,
                    Mathf.Max(iv.y, popVel.y),
                    iv.z * 0.25f + popVel.z);
                itemRig.angularVelocity *= 0.2f;
            }
        }

        public static void OnEquipped(PlayerItems items)
        {
            RestoreNow();
            if (items == null) return;
            Player? player = ItemsPlayerRef(items);
            if (player == null || !player.IsLocal || player.data == null || player.data.dead) return;
            ItemInstance? current = player.data.currentItem;
            if (current == null || player.refs == null || player.refs.ragdoll == null) return;

            Collider[] cols = GetSolidColliders(current);
            if (cols.Length == 0) return;

            Physics.SyncTransforms();

            float minY = float.MaxValue;
            float maxExtent = 0f;
            bool hasSolid = false;
            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                if (c == null || !c.enabled || c.isTrigger) continue;
                Bounds b = c.bounds;
                if (b.min.y < minY) minY = b.min.y;
                float mag = b.size.magnitude;
                if (mag > maxExtent) maxExtent = mag;
                hasSolid = true;
            }
            if (!hasSolid) return;

            if (!TryGetFloorY(player, current, out float floorY))
                return;

            // Items largos (Boom Mic, Shock Stick, Pro/Long Flashlight) requieren margen mayor al equipar
            float clearance = maxExtent > 0.70f ? 0.20f : 0.10f;
            if (minY >= floorY + clearance)
                return;

            PopItemOutOfFloor(player, current, cols, floorY, minY, graceSeconds: 0.40f, desiredFwd: 0.42f);
            _nextRescueAllowedTime = Time.unscaledTime + 0.45f;
        }

        public static void TickFixed(PlayerItems items)
        {
            Player? player = items != null ? ItemsPlayerRef(items) : null;
            if (player == null || !player.IsLocal || player.data == null || player.data.dead)
            {
                if (_guardedItem != null || DisabledColliders.Count > 0)
                    RestoreNow();
                return;
            }

            ItemInstance? current = player.data.currentItem;

            // A) Si estamos en ventana de proteccion activa, restaurar colliders al despejar el piso o vencer tiempo
            if (_guardedItem != null || DisabledColliders.Count > 0)
            {
                if (_guardedItem == null || current != _guardedItem || Time.unscaledTime >= _guardUntil)
                {
                    RestoreNow();
                    return;
                }

                bool clear = true;
                for (int i = 0; i < DisabledColliders.Count; i++)
                {
                    Collider c = DisabledColliders[i];
                    if (c == null) continue;
                    c.enabled = true;
                    if (c.bounds.min.y < _guardFloorY + 0.14f)
                        clear = false;
                    c.enabled = false;
                }
                if (clear)
                    RestoreNow();
                return;
            }

            // B) Rescate continuo anti-atasco: si en cualquier momento un item largo (Boom Mic, Shock Stick / Taser)
            //    mete la punta por debajo del piso al caminar o mirar abajo, sacarlo al instante ARRIBA y ADELANTE.
            if (current == null)
                return;

            float now = Time.unscaledTime;
            if (now < _nextProbeTime || now < _nextRescueAllowedTime)
                return;
            _nextProbeTime = now + 0.06f;

            Collider[] cols = GetSolidColliders(current);
            if (cols.Length == 0)
                return;

            float minY = float.MaxValue;
            bool hasSolid = false;
            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                if (c == null || !c.enabled || c.isTrigger) continue;
                float cy = c.bounds.min.y;
                if (cy < minY) minY = cy;
                hasSolid = true;
            }
            if (!hasSolid) return;

            if (!TryGetFloorY(player, current, out float floorY))
                return;

            // Solo intervenir si realmente atraveso por debajo de la superficie del suelo (-3cm)
            if (minY < floorY - 0.03f)
            {
                PopItemOutOfFloor(player, current, cols, floorY, minY, graceSeconds: 0.24f, desiredFwd: 0.40f);
                _nextRescueAllowedTime = now + 0.35f;
            }
        }

        private static void RestoreNow()
        {
            for (int i = 0; i < DisabledColliders.Count; i++)
            {
                if (DisabledColliders[i] != null)
                    DisabledColliders[i].enabled = true;
            }
            DisabledColliders.Clear();
            _guardedItem = null;
        }
    }

    [HarmonyPatch(typeof(PlayerItems), "Equip")]
    internal static class PlayerItemsEquipFloorPatch
    {
        private static void Postfix(PlayerItems __instance)
        {
            try { EquippedItemFloorGuard.OnEquipped(__instance); }
            catch (Exception ex) { NativeOptionsAudioVideoPlugin.Log.LogWarning($"PlayerItemsEquipFloorPatch: {ex.Message}"); }
        }
    }

    [HarmonyPatch(typeof(PlayerItems), "Unequip")]
    internal static class PlayerItemsUnequipFloorPatch
    {
        private static void Postfix(PlayerItems __instance)
        {
            if (EquippedItemFloorGuard.IsLocalItems(__instance))
                EquippedItemFloorGuard.OnUnequip();
        }
    }

    [HarmonyPatch(typeof(PlayerItems), "FixedUpdate")]
    internal static class PlayerItemsFixedFloorPatch
    {
        private static void Postfix(PlayerItems __instance)
        {
            if (__instance != null && EquippedItemFloorGuard.IsLocalItems(__instance))
                EquippedItemFloorGuard.TickFixed(__instance);
        }
    }

    // ------------------------------------------------------------------
    // 10. Fix bordes internos de la campana (oxigeno / deteccion dentro de la campana)
    //     En el juego base, DiveBellPlayerDetector usa una esfera centrada; cerca del piso y
    //     las paredes interiores la curvatura de la esfera deja un borde muerto donde el juego
    //     te cuenta como "afuera" y te sigue bajando el oxigeno aunque estes adentro.
    //     Postfix no invasivo (no toca colliders, mallas ni estados de la campana, 100% compatible
    //     con mods que modifiquen o agranden la campana): extiende la comprobacion a cilindro con
    //     linea de vision desde el centro de cada detector (si estas afuera de la pared, el rayo
    //     choca contra el casco de la campana y NO te cuenta como adentro).
    // ------------------------------------------------------------------

    [HarmonyPatch(typeof(DiveBellPlayerDetector), nameof(DiveBellPlayerDetector.CheckForPlayers))]
    internal static class DiveBellInnerEdgeOxygenFixPatch
    {
        private static readonly AccessTools.FieldRef<DiveBellPlayerDetector, Transform[]?> DetectorsRef =
            AccessTools.FieldRefAccess<DiveBellPlayerDetector, Transform[]?>("m_detectors");
        private static readonly AccessTools.FieldRef<DiveBellPlayerDetector, HashSet<Player>?> PlayersRef =
            AccessTools.FieldRefAccess<DiveBellPlayerDetector, HashSet<Player>?>("m_players");

        private static readonly RaycastHit[] LosHits = new RaycastHit[8];
        private static int _terrainPropMask = -1;

        private static bool HasWallBetween(Vector3 from, Vector3 to, Player player)
        {
            Vector3 delta = to - from;
            float dist = delta.magnitude;
            if (dist < 0.05f)
                return false;

            if (_terrainPropMask < 0)
                _terrainPropMask = HelperFunctions.GetMask(HelperFunctions.LayerType.TerrainProp);
            int count = Physics.RaycastNonAlloc(from, delta / dist, LosHits, dist, _terrainPropMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider? col = LosHits[i].collider;
                if (col == null) continue;
                if (col.transform.IsChildOf(player.transform)) continue;
                if (col.GetComponentInParent<Pickup>() != null || col.GetComponentInParent<ItemInstance>() != null)
                    continue;
                // Hay una pared solida / puerta cerrada de la campana entre el centro y el jugador
                return true;
            }
            return false;
        }

        private static void Postfix(DiveBellPlayerDetector __instance)
        {
            if (__instance == null || PlayerHandler.instance == null || PlayerHandler.instance.players == null)
                return;

            Transform[]? detectors = DetectorsRef(__instance);
            HashSet<Player>? inside = PlayersRef(__instance);
            if (detectors == null || detectors.Length == 0 || inside == null)
                return;

            List<Player> allPlayers = PlayerHandler.instance.players;
            for (int d = 0; d < detectors.Length; d++)
            {
                Transform? det = detectors[d];
                if (det == null) continue;

                // Se adapta automaticamente a lossyScale.x si otro mod cambia el tamano de la campana
                float r = det.lossyScale.x * 0.5f;
                if (r <= 0.1f) continue;

                float maxHoriz = r + 0.18f;
                float maxHorizSqr = maxHoriz * maxHoriz;
                float maxVert = r + 0.12f;
                Vector3 detPos = det.position;

                for (int p = 0; p < allPlayers.Count; p++)
                {
                    Player? player = allPlayers[p];
                    if (player == null || inside.Contains(player))
                        continue;

                    Vector3 center = ShoulderFlashlight.GetPlayerCenter(player);
                    Vector3 diff = center - detPos;
                    if (Mathf.Abs(diff.y) > maxVert)
                        continue;

                    float horizSqr = diff.x * diff.x + diff.z * diff.z;
                    if (horizSqr > maxHorizSqr)
                        continue;

                    // Solo contar si hay linea de vision limpia desde el centro de la campana (bloqueado por paredes externas)
                    if (!HasWallBetween(detPos, center, player))
                        inside.Add(player);
                }
            }
        }
    }

    // ------------------------------------------------------------------
    // 11. Correr en cualquier direccion (Any-Direction Sprint, OFF por defecto)
    //     Usa el flag nativo PlayerController.canSprintInAnyDirection mejorado:
    //     solo se activa cuando realmente hay input de movimiento (movementInput.sqrMagnitude > 0.01f),
    //     evitando el bug vanilla/mods basicos donde mantener Shift quieto gasta toda la estamina,
    //     saca el agachado o cambia el FOV sin moverse. Si esta OFF, nunca pisa otros mods.
    // ------------------------------------------------------------------

    [HarmonyPatch(typeof(PlayerController), "MovementStateChanges")]
    internal static class AnyDirectionSprintPatch
    {
        private static readonly AccessTools.FieldRef<PlayerController, Player?> PlayerRef =
            AccessTools.FieldRefAccess<PlayerController, Player?>("player");
        private static readonly AccessTools.FieldRef<PlayerController, bool> CanSprintAnyDirRef =
            AccessTools.FieldRefAccess<PlayerController, bool>("canSprintInAnyDirection");

        private static bool _managedActive;

        private static void Prefix(PlayerController __instance)
        {
            if (__instance == null) return;

            bool enabled = ModConfig.AnyDirectionSprint != null && ModConfig.AnyDirectionSprint.Value;
            if (!enabled)
            {
                if (_managedActive)
                {
                    CanSprintAnyDirRef(__instance) = false;
                    _managedActive = false;
                }
                return;
            }

            Player? p = PlayerRef(__instance);
            if (p == null || p.input == null || !p.IsLocal)
                return;

            _managedActive = true;
            // Solo habilitar sprint multidireccional cuando el jugador realmente se esta moviendo
            bool isMoving = p.input.movementInput.sqrMagnitude > 0.01f;
            CanSprintAnyDirRef(__instance) = isMoving;
        }
    }
}
