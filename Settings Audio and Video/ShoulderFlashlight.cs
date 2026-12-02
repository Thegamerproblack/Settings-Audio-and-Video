using System;
using System.Collections.Generic;
using DefaultNamespace;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;
using PhotonHashtable = ExitGames.Client.Photon.Hashtable;

namespace CW_NativeOptionsAudioVideo
{
    /// <summary>
    /// Linterna en el pecho/hombro (sin ocupar espacio en el inventario):
    ///  - Con una linterna en la mano + toque de [F]: la monta en el pecho y libera el slot.
    ///  - Con una linterna ya montada + toque de [F]: prende/apaga manos libres.
    ///  - Sosteniendo OTRA linterna + toque de [F]: suelta la vieja al piso y monta la nueva.
    ///  - Mantener [F] (0.55s): suelta la linterna al piso como Pickup real (conservando bateria).
    ///  - Se recarga en la estacion de bateria de la casa, se sincroniza con amigos en multijugador
    ///    y se conserva al guardar o salir de la partida.
    /// </summary>
    internal static class ShoulderFlashlight
    {
        internal const string ShoulderItemPropKey = "CWMod_ShoulderItem";
        internal const string ShoulderOnPropKey = "CWMod_ShoulderOn";

        private static readonly AccessTools.FieldRef<Flashlight, OnOffEntry?> OnOffRef =
            AccessTools.FieldRefAccess<Flashlight, OnOffEntry?>("m_onOffEntry");
        private static readonly AccessTools.FieldRef<Flashlight, BatteryEntry?> BatteryRef =
            AccessTools.FieldRefAccess<Flashlight, BatteryEntry?>("m_batteryEntry");
        private static readonly AccessTools.FieldRef<Flashlight, Light?> LightRef =
            AccessTools.FieldRefAccess<Flashlight, Light?>("m_light");
        private static readonly AccessTools.FieldRef<Flashlight, GameObject?> TriggerRef =
            AccessTools.FieldRefAccess<Flashlight, GameObject?>("trigger");

        private static readonly Func<Player, Vector3>? PlayerCenterFn = BuildPlayerCenterDelegate();

        private static Func<Player, Vector3>? BuildPlayerCenterDelegate()
        {
            var m = AccessTools.Method(typeof(Player), "Center");
            return m != null ? AccessTools.MethodDelegate<Func<Player, Vector3>>(m) : null;
        }

        internal static Vector3 GetPlayerCenter(Player player)
        {
            if (PlayerCenterFn != null)
            {
                try { return PlayerCenterFn(player); }
                catch { }
            }
            if (player.refs != null && player.refs.headPos != null)
                return player.refs.headPos.position - Vector3.up * 0.45f;
            return player.transform.position + Vector3.up * 1.0f;
        }

        private static Item? _mountedItem;
        private static ItemInstanceData? _mountedData;
        private static GameObject? _mountedObject;
        private static Flashlight? _mountedFlashlight;
        private static Light? _mountedLight;
        private static bool _localVisualThirdPerson;

        // Evita que los items sostenidos en la mano (camara, microfono, etc.) proyecten sombra
        // y tapen la luz de la linterna montada en el pecho.
        private static int _suppressedItemId;
        private static readonly List<(Renderer Rend, UnityEngine.Rendering.ShadowCastingMode Original)> SuppressedHeldShadows =
            new List<(Renderer, UnityEngine.Rendering.ShadowCastingMode)>(8);

        private static float _holdTimer;
        private static bool _holdHandled;
        private static float _lastRechargeTime = -10f;
        private static float _nextDirtySyncTime;

        // Estado ultimo enviado por Photon CustomProperties (evita enviar paquetes repetidos)
        private static int _lastSyncedItemId = -1;
        private static bool _lastSyncedOn;

        // Visuales de linternas en el pecho de otros jugadores (multijugador)
        private sealed class RemoteVisual
        {
            public GameObject? Root;
            public byte ItemId;
            public bool IsOn;
            public Light? Light;
            public MeshRenderer? Beam;
            public MeshRenderer? Bright;
            public GameObject? Trigger;
        }

        private static readonly Dictionary<int, RemoteVisual> RemoteVisuals = new Dictionary<int, RemoteVisual>(4);
        private static readonly HashSet<int> ActiveRemoteActors = new HashSet<int>();
        private static readonly List<int> StaleActorsBuffer = new List<int>(4);
        private static float _nextRemoteSyncTime;

        // Registro breve en el Host de pickups recientes para evitar duplicados si un cliente
        // suelta la linterna al salir justo antes de OnPlayerLeftRoom.
        private struct RecentPickup
        {
            public byte ItemId;
            public Vector3 Pos;
            public float Time;
        }
        private static readonly List<RecentPickup> RecentHostPickups = new List<RecentPickup>(8);

        public static bool HasMounted => _mountedItem != null && _mountedData != null;
        internal static Item? MountedItem => _mountedItem;
        public static bool IsCharging => HasMounted && (Time.unscaledTime - _lastRechargeTime) < 0.25f;

        public static bool IsMountedOn
        {
            get
            {
                if (!HasMounted) return false;
                if (_mountedFlashlight != null)
                {
                    OnOffEntry? onOff = OnOffRef(_mountedFlashlight);
                    BatteryEntry? bat = BatteryRef(_mountedFlashlight);
                    return onOff != null && onOff.on && (bat == null || bat.m_charge > 0f);
                }
                if (_mountedData != null && _mountedData.TryGetEntry(out OnOffEntry savedOnOff))
                {
                    if (_mountedData.TryGetEntry(out BatteryEntry savedBat))
                        return savedOnOff.on && savedBat.m_charge > 0f;
                    return savedOnOff.on;
                }
                return false;
            }
        }

        public static float MountedBatteryPercent
        {
            get
            {
                BatteryEntry? bat = GetMountedBatteryEntry();
                if (bat == null || bat.m_maxCharge <= 0.0001f)
                    return 1f;
                return Mathf.Clamp01(bat.m_charge / bat.m_maxCharge);
            }
        }

        internal static BatteryEntry? GetMountedBatteryEntry()
        {
            if (!HasMounted) return null;
            if (_mountedFlashlight != null)
            {
                BatteryEntry? b = BatteryRef(_mountedFlashlight);
                if (b != null) return b;
            }
            if (_mountedData != null && _mountedData.TryGetEntry(out BatteryEntry entry))
                return entry;
            return null;
        }

        internal static Vector3 GetMountedWorldPos(Player player)
        {
            if (_mountedObject != null)
                return _mountedObject.transform.position;
            return GetPlayerCenter(player) + Vector3.up * 0.25f;
        }

        internal static void MarkRecharging(BatteryEntry entry)
        {
            _lastRechargeTime = Time.unscaledTime;
            float now = Time.unscaledTime;
            if (now >= _nextDirtySyncTime || entry.m_charge >= entry.m_maxCharge - 0.01f)
            {
                _nextDirtySyncTime = now + 0.4f;
                entry.SetDirty();
            }
        }

        public static void OnSceneLoaded(string sceneName)
        {
            RecentHostPickups.Clear();
            ClearRemoteVisuals();
            _nextRemoteSyncTime = 0f;
            _lastRechargeTime = -10f;

            if (sceneName.IndexOf("MainMenu", StringComparison.OrdinalIgnoreCase) >= 0)
                ClearAll();
            else
                ClearVisualOnly();

            HudOverlay.RefreshVisibility();
        }

        public static void ClearAll()
        {
            bool hadMounted = _mountedItem != null;
            ClearVisualOnly();
            _mountedItem = null;
            _mountedData = null;
            _lastRechargeTime = -10f;
            if (hadMounted || _lastSyncedItemId != -1)
                SyncMountedProperties(force: true);
            HudOverlay.RefreshVisibility();
        }

        public static void ClearRemoteVisuals()
        {
            foreach (var kv in RemoteVisuals)
            {
                if (kv.Value.Root != null)
                    UnityEngine.Object.Destroy(kv.Value.Root);
            }
            RemoteVisuals.Clear();
        }

        private static void SyncMountedProperties(bool force = false)
        {
            try
            {
                if (!PhotonNetwork.InRoom || PhotonNetwork.LocalPlayer == null)
                {
                    _lastSyncedItemId = -1;
                    return;
                }

                int itemId = HasMounted && _mountedItem != null ? _mountedItem.id : -1;
                bool isOn = itemId >= 0 && IsMountedOn;

                if (!force && itemId == _lastSyncedItemId && isOn == _lastSyncedOn)
                    return;

                _lastSyncedItemId = itemId;
                _lastSyncedOn = isOn;

                var props = new PhotonHashtable
                {
                    [ShoulderItemPropKey] = itemId >= 0 ? (object)(byte)itemId : null,
                    [ShoulderOnPropKey] = itemId >= 0 ? (object)isOn : null
                };
                PhotonNetwork.LocalPlayer.SetCustomProperties(props);
            }
            catch { }
        }

        internal static void NoteHostPickup(Pickup? pickup)
        {
            if (pickup == null || !PhotonNetwork.IsMasterClient)
                return;
            try
            {
                if (pickup.itemInstance == null || pickup.itemInstance.item == null)
                    return;
                float now = Time.unscaledTime;
                for (int i = RecentHostPickups.Count - 1; i >= 0; i--)
                {
                    if (now - RecentHostPickups[i].Time > 3f)
                        RecentHostPickups.RemoveAt(i);
                }
                RecentHostPickups.Add(new RecentPickup
                {
                    ItemId = pickup.itemInstance.item.id,
                    Pos = pickup.transform.position,
                    Time = now
                });
            }
            catch { }
        }

        internal static bool WasRecentlyDroppedNear(byte itemId, Vector3 pos, float maxDist, float maxAge)
        {
            float now = Time.unscaledTime;
            float maxDistSqr = maxDist * maxDist;
            for (int i = RecentHostPickups.Count - 1; i >= 0; i--)
            {
                RecentPickup rp = RecentHostPickups[i];
                if (now - rp.Time > maxAge)
                {
                    RecentHostPickups.RemoveAt(i);
                    continue;
                }
                if (rp.ItemId == itemId && (rp.Pos - pos).sqrMagnitude <= maxDistSqr)
                    return true;
            }
            return false;
        }

        private static void ClearVisualOnly()
        {
            RestoreHeldItemShadows();
            if (_mountedObject != null)
                UnityEngine.Object.Destroy(_mountedObject);
            _mountedObject = null;
            _mountedFlashlight = null;
            _mountedLight = null;
            _localVisualThirdPerson = false;
        }

        private static void UpdateHeldItemShadows(Player player)
        {
            ItemInstance? held = player.data != null ? player.data.currentItem : null;
            int id = held != null ? held.GetInstanceID() : 0;
            if (id == _suppressedItemId)
                return;

            RestoreHeldItemShadows();
            if (held == null)
                return;

            _suppressedItemId = id;
            Renderer[] rends = held.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                var orig = r.shadowCastingMode;
                if (orig != UnityEngine.Rendering.ShadowCastingMode.Off)
                {
                    SuppressedHeldShadows.Add((r, orig));
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        private static void RestoreHeldItemShadows()
        {
            for (int i = 0; i < SuppressedHeldShadows.Count; i++)
            {
                var entry = SuppressedHeldShadows[i];
                if (entry.Rend != null)
                    entry.Rend.shadowCastingMode = entry.Original;
            }
            SuppressedHeldShadows.Clear();
            _suppressedItemId = 0;
        }

        public static void Tick()
        {
            // Mantener visibles las linternas en el pecho de los amigos en multijugador
            // incluso si el jugador local desactivo montarse la suya propia.
            if (Time.unscaledTime >= _nextRemoteSyncTime)
            {
                _nextRemoteSyncTime = Time.unscaledTime + 0.15f;
                TickRemoteVisuals();
            }

            if (ModConfig.ShoulderFlashlightEnabled == null || !ModConfig.ShoulderFlashlightEnabled.Value)
            {
                if (HasMounted)
                    TryDropMounted(Player.localPlayer);
                return;
            }

            Player? player = Player.localPlayer;
            if (player == null || player.data == null || !player.IsLocal)
                return;

            // Si murio el jugador, soltar la linterna del pecho al piso
            if (player.data.dead && HasMounted)
            {
                TryDropMounted(player);
                return;
            }

            // Mantener la linterna montada si cambio de escena o se recreo el jugador
            if (HasMounted && _mountedObject == null && MainCamera.instance != null)
                SpawnMountedVisual(player);

            if (HasMounted && _mountedObject != null)
            {
                // Evitar que m_charge baje de 0 (en vanilla Flashlight.Update resta deltaTime sin clamp)
                BatteryEntry? bat = GetMountedBatteryEntry();
                if (bat != null && bat.m_charge < 0f)
                    bat.m_charge = 0f;

                // Adaptar posicion/visibilidad segun 1ra o 3ra persona
                bool wantThirdPerson = ThirdPersonCamera.IsActive && player.refs != null && player.refs.headPos != null;
                Transform? expectedParent = wantThirdPerson
                    ? player.refs!.headPos
                    : (MainCamera.instance != null ? MainCamera.instance.transform : null);

                if (expectedParent != null &&
                    (_mountedObject.transform.parent != expectedParent || _localVisualThirdPerson != wantThirdPerson))
                {
                    AttachLocalVisual(player, wantThirdPerson);
                }

                // Evitar que los items equipados en la mano (camara, boom mic, etc.) tapen la luz del pecho
                UpdateHeldItemShadows(player);

                // Sincronizar con amigos si cambio el estado ON/OFF (por ej. al quedarse sin bateria o al recargar)
                SyncMountedProperties();
            }

            if (player.HasLockedInput() || Cursor.visible)
            {
                _holdTimer = 0f;
                _holdHandled = false;
                return;
            }

            KeyCode key = ModConfig.ShoulderFlashlightKey != null ? ModConfig.ShoulderFlashlightKey.Value : KeyCode.F;

            if (Input.GetKeyDown(key))
            {
                _holdTimer = 0f;
                _holdHandled = false;
            }
            else if (Input.GetKey(key))
            {
                _holdTimer += Time.unscaledDeltaTime;
                if (!_holdHandled && _holdTimer >= 0.55f && HasMounted)
                {
                    _holdHandled = true;
                    TryDropMounted(player);
                }
            }
            else if (Input.GetKeyUp(key))
            {
                if (!_holdHandled)
                    HandleTap(player);
                _holdTimer = 0f;
                _holdHandled = false;
            }
        }

        private static void TickRemoteVisuals()
        {
            if (!PhotonNetwork.InRoom || PlayerHandler.instance == null || PlayerHandler.instance.players == null)
            {
                if (RemoteVisuals.Count > 0)
                    ClearRemoteVisuals();
                return;
            }

            ActiveRemoteActors.Clear();
            List<Player> players = PlayerHandler.instance.players;
            for (int i = 0; i < players.Count; i++)
            {
                Player? p = players[i];
                if (p == null || p.IsLocal || p.data == null || p.refs == null ||
                    p.refs.view == null || p.refs.view.Owner == null || p.refs.headPos == null)
                    continue;

                int actor = p.refs.view.Owner.ActorNumber;
                ActiveRemoteActors.Add(actor);

                if (p.data.dead)
                {
                    RemoveRemoteVisual(actor);
                    continue;
                }

                PhotonHashtable? props = p.refs.view.Owner.CustomProperties;
                if (props == null || !props.TryGetValue(ShoulderItemPropKey, out object rawId) || !(rawId is byte itemId))
                {
                    RemoveRemoteVisual(actor);
                    continue;
                }

                bool isOn = props.TryGetValue(ShoulderOnPropKey, out object rawOn) && rawOn is bool bOn && bOn;

                if (!RemoteVisuals.TryGetValue(actor, out RemoteVisual? rv) || rv == null || rv.Root == null || rv.ItemId != itemId)
                {
                    RemoveRemoteVisual(actor);
                    rv = CreateRemoteVisual(actor, itemId, p.refs.headPos, isOn);
                    if (rv == null) continue;
                    RemoteVisuals[actor] = rv;
                }
                else
                {
                    if (rv.Root.transform.parent != p.refs.headPos)
                        AttachRemoteTransform(rv, p.refs.headPos);
                    if (rv.IsOn != isOn)
                    {
                        rv.IsOn = isOn;
                        ApplyRemoteLightState(rv, isOn);
                    }
                }
            }

            if (RemoteVisuals.Count > 0)
            {
                StaleActorsBuffer.Clear();
                foreach (int actor in RemoteVisuals.Keys)
                {
                    if (!ActiveRemoteActors.Contains(actor))
                        StaleActorsBuffer.Add(actor);
                }
                for (int i = 0; i < StaleActorsBuffer.Count; i++)
                    RemoveRemoteVisual(StaleActorsBuffer[i]);
            }
        }

        private static RemoteVisual? CreateRemoteVisual(int actor, byte itemId, Transform headPos, bool isOn)
        {
            try
            {
                if (!ItemDatabase.TryGetItemFromID(itemId, out Item item) || item == null || item.itemObject == null)
                    return null;

                GameObject root = UnityEngine.Object.Instantiate(item.itemObject);
                root.name = $"CWMod_RemoteShoulder_{actor}";

                Light? light = null;
                GameObject? trig = null;

                Flashlight? fl = root.GetComponentInChildren<Flashlight>(true);
                if (fl != null)
                {
                    light = LightRef(fl);
                    trig = TriggerRef(fl);
                    UnityEngine.Object.Destroy(fl);
                }
                else
                {
                    light = root.GetComponentInChildren<Light>(true);
                }

                // Destruir colliders fisicos del cuerpo, pero CONSERVAR el collider trigger de luz
                // (FlashLightTrigger) para que monstruos como Snatcho reaccionen a la linterna en el pecho
                // tambien en multijugador cuando el host corre la IA.
                foreach (Collider col in root.GetComponentsInChildren<Collider>(true))
                {
                    if (trig != null && col.transform.IsChildOf(trig.transform))
                    {
                        col.isTrigger = true;
                        col.enabled = true;
                        continue;
                    }
                    UnityEngine.Object.Destroy(col);
                }
                foreach (Rigidbody rb in root.GetComponentsInChildren<Rigidbody>(true))
                {
                    if (trig != null && rb.gameObject == trig)
                    {
                        rb.isKinematic = true;
                        rb.useGravity = false;
                        continue;
                    }
                    UnityEngine.Object.Destroy(rb);
                }
                foreach (Interactable inter in root.GetComponentsInChildren<Interactable>(true))
                    inter.enabled = false;

                if (trig != null)
                {
                    Rigidbody? trigRb = trig.GetComponent<Rigidbody>();
                    if (trigRb == null) trigRb = trig.AddComponent<Rigidbody>();
                    if (trigRb != null)
                    {
                        trigRb.isKinematic = true;
                        trigRb.useGravity = false;
                    }
                }

                ItemInstance? inst = root.GetComponent<ItemInstance>();
                if (inst != null) UnityEngine.Object.Destroy(inst);

                foreach (BatteryDisplay bd in root.GetComponentsInChildren<BatteryDisplay>(true))
                    UnityEngine.Object.Destroy(bd);

                // Mantener invisible el modelo 3D tambien en amigos: solo se proyecta la luz real
                foreach (Renderer rend in root.GetComponentsInChildren<Renderer>(true))
                {
                    rend.forceRenderingOff = true;
                    rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                if (light != null)
                    light.shadowNearPlane = 0.65f;

                var rv = new RemoteVisual
                {
                    Root = root,
                    ItemId = itemId,
                    IsOn = isOn,
                    Light = light,
                    Beam = null,
                    Bright = null,
                    Trigger = trig
                };

                AttachRemoteTransform(rv, headPos);
                ApplyRemoteLightState(rv, isOn);
                return rv;
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"ShoulderFlashlight CreateRemoteVisual: {ex.Message}");
                return null;
            }
        }

        private static void AttachRemoteTransform(RemoteVisual rv, Transform headPos)
        {
            if (rv.Root == null) return;
            Transform t = rv.Root.transform;
            t.SetParent(headPos, false);
            t.localPosition = new Vector3(0f, -0.24f, 0.14f);
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;

            if (rv.Light != null)
            {
                rv.Light.transform.localPosition = new Vector3(0f, 0f, 0.24f);
                rv.Light.transform.localRotation = Quaternion.identity;
                rv.Light.shadowNearPlane = 0.65f;
            }
        }

        private static void ApplyRemoteLightState(RemoteVisual rv, bool isOn)
        {
            if (rv.Light != null) rv.Light.enabled = isOn;
            if (rv.Beam != null) rv.Beam.enabled = isOn;
            if (rv.Bright != null) rv.Bright.enabled = isOn;
            if (rv.Trigger != null && rv.Trigger.activeSelf != isOn)
                rv.Trigger.SetActive(isOn);
        }

        private static void RemoveRemoteVisual(int actor)
        {
            if (RemoteVisuals.TryGetValue(actor, out RemoteVisual rv))
            {
                if (rv.Root != null)
                    UnityEngine.Object.Destroy(rv.Root);
                RemoteVisuals.Remove(actor);
            }
        }

        private static void HandleTap(Player player)
        {
            // 1. Si tiene una linterna en la mano, montarla en el pecho (soltando la anterior si habia)
            ItemInstance? held = player.data.currentItem;
            Flashlight? heldFlash = held != null ? held.GetComponentInChildren<Flashlight>() : null;

            if (held != null && heldFlash != null)
            {
                if (player.TryGetInventory(out PlayerInventory inv))
                {
                    int slot = player.data.selectedItemSlot;
                    if (inv.TryRemoveItemFromSlot(slot, out ItemDescriptor desc) && desc.item != null)
                    {
                        if (HasMounted)
                            TryDropMounted(player);

                        MountDirect(player, desc.item, desc.data);
                        return;
                    }
                }
            }

            // 2. Si no tiene linterna en la mano pero si una en el pecho, prender/apagar
            if (HasMounted && _mountedFlashlight != null)
            {
                OnOffEntry? entry = OnOffRef(_mountedFlashlight);
                if (entry != null)
                {
                    entry.on = !entry.on;
                    entry.SetDirty();
                    if (_mountedLight != null)
                    {
                        BatteryEntry? b = BatteryRef(_mountedFlashlight);
                        float charge = b != null ? b.m_charge : 1f;
                        bool nowOn = entry.on && charge > 0f;
                        _mountedLight.enabled = nowOn;
                        GameObject? trig = TriggerRef(_mountedFlashlight);
                        if (trig != null && trig.activeSelf != nowOn)
                            trig.SetActive(nowOn);
                    }
                    SyncMountedProperties(force: true);
                }
            }
        }

        internal static void MountDirect(Player player, Item item, ItemInstanceData? data)
        {
            if (player == null || item == null) return;
            _mountedItem = item;
            _mountedData = data ?? new ItemInstanceData(Guid.NewGuid());
            SpawnMountedVisual(player);
            SyncMountedProperties(force: true);
            HudOverlay.RefreshVisibility();
            KeyCode key = ModConfig.ShoulderFlashlightKey != null ? ModConfig.ShoulderFlashlightKey.Value : KeyCode.F;
            string itemName = item.GetLocalizedDisplayName();
            ShowHelmetHint(ModLocale.Pick(
                $"Chest: {itemName} (Tap {key} = ON/OFF, Hold = Drop)",
                $"Pecho: {itemName} (Toque {key} = ON/OFF, Mantener = Soltar)",
                $"На груди: {itemName} ({key} = ВКЛ/ВЫКЛ, Удерж. = Бросить)"));
        }

        private static void SpawnMountedVisual(Player player)
        {
            ClearVisualOnly();
            if (_mountedItem == null || _mountedData == null || _mountedItem.itemObject == null || MainCamera.instance == null)
                return;

            try
            {
                _mountedObject = UnityEngine.Object.Instantiate(_mountedItem.itemObject);
                _mountedObject.name = "CWMod_ShoulderFlashlight";

                _mountedFlashlight = _mountedObject.GetComponentInChildren<Flashlight>(true);
                GameObject? trigObj = _mountedFlashlight != null ? TriggerRef(_mountedFlashlight) : null;

                // Eliminar fisica, hitboxes e interactables del cuerpo, pero CONSERVAR el collider
                // trigger de luz (FlashLightTrigger) para que la luz del pecho espante a Snatcho y otros bots.
                foreach (Collider col in _mountedObject.GetComponentsInChildren<Collider>(true))
                {
                    if (trigObj != null && col.transform.IsChildOf(trigObj.transform))
                    {
                        col.isTrigger = true;
                        col.enabled = true;
                        continue;
                    }
                    UnityEngine.Object.Destroy(col);
                }
                foreach (Rigidbody rb in _mountedObject.GetComponentsInChildren<Rigidbody>(true))
                {
                    if (trigObj != null && rb.gameObject == trigObj)
                    {
                        rb.isKinematic = true;
                        rb.useGravity = false;
                        continue;
                    }
                    UnityEngine.Object.Destroy(rb);
                }
                foreach (Interactable inter in _mountedObject.GetComponentsInChildren<Interactable>(true))
                    inter.enabled = false;

                if (trigObj != null)
                {
                    Rigidbody? trigRb = trigObj.GetComponent<Rigidbody>();
                    if (trigRb == null) trigRb = trigObj.AddComponent<Rigidbody>();
                    if (trigRb != null)
                    {
                        trigRb.isKinematic = true;
                        trigRb.useGravity = false;
                    }
                }

                // Desactivar ItemInstance para evitar que interfiera con manos/ragdoll
                ItemInstance? inst = _mountedObject.GetComponent<ItemInstance>();
                if (inst != null) inst.enabled = false;

                if (_mountedFlashlight != null)
                {
                    _mountedFlashlight.isHeldByMe = false;
                    _mountedFlashlight.isHeld = true;
                    _mountedFlashlight.ConfigItem(_mountedData, player.refs != null ? player.refs.view : null);
                    _mountedLight = LightRef(_mountedFlashlight);
                }

                // Mantener la linterna siempre invisible (1ra y 3ra persona): solo proyecta la luz real
                foreach (Renderer rend in _mountedObject.GetComponentsInChildren<Renderer>(true))
                {
                    rend.forceRenderingOff = true;
                    rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                if (_mountedLight != null)
                    _mountedLight.shadowNearPlane = 0.65f;

                bool thirdPerson = ThirdPersonCamera.IsActive && player.refs != null && player.refs.headPos != null;
                AttachLocalVisual(player, thirdPerson);
                UpdateHeldItemShadows(player);
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"ShoulderFlashlight SpawnMountedVisual: {ex.Message}");
                ClearVisualOnly();
            }
        }

        private static void AttachLocalVisual(Player player, bool thirdPerson)
        {
            if (_mountedObject == null) return;
            Transform t = _mountedObject.transform;
            _localVisualThirdPerson = thirdPerson;

            if (thirdPerson && player.refs != null && player.refs.headPos != null)
            {
                // En 3ra persona: linterna invisible, luz centrada saliendo desde el pecho hacia donde miras
                t.SetParent(player.refs.headPos, false);
                t.localPosition = new Vector3(0f, -0.24f, 0.14f);
                t.localRotation = Quaternion.identity;
                t.localScale = Vector3.one;

                if (_mountedLight != null)
                {
                    _mountedLight.transform.localPosition = new Vector3(0f, 0f, 0.24f);
                    _mountedLight.transform.localRotation = Quaternion.identity;
                    _mountedLight.shadowNearPlane = 0.65f;
                }
            }
            else if (MainCamera.instance != null)
            {
                // En 1ra persona: linterna invisible, luz centrada y limpia por delante del pecho
                // (z = +0.10 para que FlashLightTrigger.LineCheck arranque delante de la camara sin trabarse en paredes)
                t.SetParent(MainCamera.instance.transform, false);
                t.localPosition = new Vector3(0f, -0.24f, 0.10f);
                t.localRotation = Quaternion.identity;
                t.localScale = Vector3.one;

                if (_mountedLight != null)
                {
                    _mountedLight.transform.localPosition = new Vector3(0f, 0f, 0.14f);
                    _mountedLight.transform.localRotation = Quaternion.identity;
                    _mountedLight.shadowNearPlane = 0.65f;
                }
            }
        }

        internal static void ComputeSafeDropPose(Player player, out Vector3 pos, out Quaternion rot)
        {
            Transform? cam = MainCamera.instance != null ? MainCamera.instance.transform : null;
            bool alive = player.data != null && !player.data.dead;

            Vector3 flatFwd = cam != null ? cam.forward : player.transform.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.001f)
            {
                flatFwd = player.transform.forward;
                flatFwd.y = 0f;
            }
            flatFwd = flatFwd.sqrMagnitude > 0.001f ? flatFwd.normalized : Vector3.forward;

            Vector3 center = GetPlayerCenter(player);
            Vector3 origin = (alive && cam != null)
                ? cam.position
                : center + Vector3.up * 0.45f;

            int worldMask = HelperFunctions.GetMask(HelperFunctions.LayerType.TerrainProp);

            // Evitar spawnear dentro de una pared delante del jugador
            float forwardDist = 0.55f;
            if (Physics.Raycast(origin, flatFwd, out RaycastHit wallHit, forwardDist + 0.25f, worldMask, QueryTriggerInteraction.Ignore))
                forwardDist = Mathf.Max(0.12f, wallHit.distance - 0.28f);

            pos = origin + flatFwd * forwardDist;

            // Garantizar altura segura sobre el piso para que linternas largas nunca queden clavadas en el suelo
            if (Physics.Raycast(pos + Vector3.up * 0.6f, Vector3.down, out RaycastHit floorHit, 4.0f, worldMask, QueryTriggerInteraction.Ignore))
                pos.y = Mathf.Max(pos.y, floorHit.point.y + 0.6f);
            else
                pos.y = Mathf.Max(pos.y, center.y + 0.35f);

            rot = Quaternion.LookRotation(flatFwd, Vector3.up);
        }

        public static void TryDropMounted(Player? player, bool showHint = true)
        {
            if (!HasMounted) return;

            Item? item = _mountedItem;
            ItemInstanceData? data = _mountedData;
            ClearAll();

            if (player == null || item == null || data == null)
                return;

            try
            {
                ComputeSafeDropPose(player, out Vector3 pos, out Quaternion rot);
                player.RequestCreatePickup(item, data, pos, rot);
                if (showHint)
                    ShowHelmetHint($"Dropped shoulder {item.GetLocalizedDisplayName()}");
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"ShoulderFlashlight Drop: {ex.Message}");
            }
        }

        private static void ShowHelmetHint(string text)
        {
            try
            {
                if (HelmetText.Instance != null)
                    HelmetText.Instance.SetHelmetText(text, 2.5f);
            }
            catch { }
        }
    }

    /// <summary>
    /// Permite que la estacion de recarga de baterias de la casa recargue tambien la linterna
    /// montada en el pecho (con la misma velocidad y particulas del juego).
    /// </summary>
    [HarmonyPatch(typeof(BatteryRechargeStation), "LateUpdate")]
    internal static class ShoulderFlashlightRechargePatch
    {
        private static readonly AccessTools.FieldRef<BatteryRechargeStation, float> RateRef =
            AccessTools.FieldRefAccess<BatteryRechargeStation, float>("rechargeRate");
        private static readonly AccessTools.FieldRef<BatteryRechargeStation, float> RangeRef =
            AccessTools.FieldRefAccess<BatteryRechargeStation, float>("range");
        private static readonly AccessTools.FieldRef<BatteryRechargeStation, ParticleSystem?> PartRef =
            AccessTools.FieldRefAccess<BatteryRechargeStation, ParticleSystem?>("part");
        private static readonly AccessTools.FieldRef<BatteryRechargeStation, Transform?> FieldRef =
            AccessTools.FieldRefAccess<BatteryRechargeStation, Transform?>("field");

        private static void Postfix(BatteryRechargeStation __instance)
        {
            if (!ShoulderFlashlight.HasMounted || __instance == null)
                return;

            Player? player = Player.localPlayer;
            if (player == null || player.data == null || player.data.dead)
                return;

            float range = RangeRef(__instance);
            Vector3 center = ShoulderFlashlight.GetPlayerCenter(player);
            if ((center - __instance.transform.position).sqrMagnitude > range * range)
                return;

            BatteryEntry? entry = ShoulderFlashlight.GetMountedBatteryEntry();
            if (entry == null || entry.m_maxCharge <= 0f || entry.m_charge >= entry.m_maxCharge)
                return;

            if (entry.m_charge < 0f)
                entry.m_charge = 0f;

            entry.AddCharge(RateRef(__instance) * Time.deltaTime);
            ShoulderFlashlight.MarkRecharging(entry);

            Transform? field = FieldRef(__instance);
            if (field != null)
                field.position = ShoulderFlashlight.GetMountedWorldPos(player);

            ParticleSystem? part = PartRef(__instance);
            if (part != null && !part.isPlaying)
                part.Play();
        }
    }

    /// <summary>
    /// Incluye la linterna montada en el pecho (del host y de clientes con el mod)
    /// dentro del guardado de inventario para que nunca despawnee al guardar y salir.
    /// </summary>
    [HarmonyPatch(typeof(SaveLoadHandler), "SerializeInventoryItems")]
    internal static class ShoulderFlashlightSavePatch
    {
        private static void Postfix(ref SavedInventoryItem[] __result)
        {
            try
            {
                List<SavedInventoryItem>? extras = null;

                if (ShoulderFlashlight.HasMounted && ShoulderFlashlight.MountedItem != null &&
                    ShoulderFlashlight.MountedItem.itemType != Item.ItemType.Camera)
                {
                    extras = new List<SavedInventoryItem>(2)
                    {
                        new SavedInventoryItem(ShoulderFlashlight.MountedItem)
                    };
                }

                if (PhotonNetwork.InRoom && PhotonNetwork.PlayerList != null)
                {
                    foreach (Photon.Realtime.Player p in PhotonNetwork.PlayerList)
                    {
                        if (p == null || p.IsLocal || p.CustomProperties == null)
                            continue;
                        if (p.CustomProperties.TryGetValue(ShoulderFlashlight.ShoulderItemPropKey, out object rawId) &&
                            rawId is byte itemId &&
                            ItemDatabase.TryGetItemFromID(itemId, out Item remoteItem) &&
                            remoteItem != null &&
                            remoteItem.itemType != Item.ItemType.Camera)
                        {
                            extras ??= new List<SavedInventoryItem>(2);
                            extras.Add(new SavedInventoryItem(remoteItem));
                        }
                    }
                }

                if (extras == null || extras.Count == 0)
                    return;

                int baseLen = __result != null ? __result.Length : 0;
                var merged = new SavedInventoryItem[baseLen + extras.Count];
                if (__result != null && baseLen > 0)
                    Array.Copy(__result, merged, baseLen);
                for (int i = 0; i < extras.Count; i++)
                    merged[baseLen + i] = extras[i];
                __result = merged;
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"ShoulderFlashlightSavePatch: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Si un cliente sale de la partida con una linterna en el pecho, la suelta de forma segura
    /// y envia el paquete de red antes de desconectarse para que no desaparezca del lobby.
    /// </summary>
    [HarmonyPatch(typeof(ConnectionStateHandler), "Disconnect")]
    internal static class ShoulderFlashlightDisconnectPatch
    {
        private static void Prefix()
        {
            try
            {
                if (!ShoulderFlashlight.HasMounted || !PhotonNetwork.InRoom)
                    return;

                if (!PhotonNetwork.IsMasterClient)
                {
                    Player? local = Player.localPlayer;
                    if (local != null && local.IsLocal)
                    {
                        ShoulderFlashlight.TryDropMounted(local, showHint: false);
                        PhotonNetwork.SendAllOutgoingCommands();
                    }
                }
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"ShoulderFlashlightDisconnectPatch: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Registra brevemente en el Host los pickups creados para evitar duplicados en OnPlayerLeftRoom.
    /// </summary>
    [HarmonyPatch(typeof(PickupHandler), nameof(PickupHandler.RegisterPickup))]
    internal static class ShoulderFlashlightPickupTrackPatch
    {
        private static void Postfix(Pickup pickup)
        {
            ShoulderFlashlight.NoteHostPickup(pickup);
        }
    }

    /// <summary>
    /// Respaldo en el Host: si un cliente con el mod crashea o cierra con Alt+F4 teniendo linterna
    /// en el pecho, el Host la spawnea segura en el piso donde estaba el jugador.
    /// </summary>
    [HarmonyPatch(typeof(PhotonGameLobbyHandler), "OnPlayerLeftRoom")]
    internal static class ShoulderFlashlightPlayerLeftPatch
    {
        private static void Prefix(Photon.Realtime.Player player)
        {
            try
            {
                if (!PhotonNetwork.IsMasterClient || player == null || player.IsLocal || player.CustomProperties == null)
                    return;

                if (!player.CustomProperties.TryGetValue(ShoulderFlashlight.ShoulderItemPropKey, out object rawId) ||
                    !(rawId is byte itemId))
                    return;

                if (PlayerHandler.instance == null ||
                    !PlayerHandler.instance.TryGetPlayerFromOwnerID(player.ActorNumber, out Player leavingPlayer) ||
                    leavingPlayer == null)
                    return;

                Vector3 dropPos = ShoulderFlashlight.GetPlayerCenter(leavingPlayer) + Vector3.up * 0.45f;
                int worldMask = HelperFunctions.GetMask(HelperFunctions.LayerType.TerrainProp);
                if (Physics.Raycast(dropPos + Vector3.up * 0.6f, Vector3.down, out RaycastHit floorHit, 4.0f, worldMask, QueryTriggerInteraction.Ignore))
                    dropPos.y = Mathf.Max(dropPos.y, floorHit.point.y + 0.6f);

                if (ShoulderFlashlight.WasRecentlyDroppedNear(itemId, dropPos, 3.5f, 2.5f))
                    return;

                if (ItemDatabase.TryGetItemFromID(itemId, out Item item) && item != null && item.itemType != Item.ItemType.Camera)
                {
                    PickupHandler.CreatePickup(item.id, new ItemInstanceData(Guid.NewGuid()), dropPos, Quaternion.identity);
                }
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"ShoulderFlashlightPlayerLeftPatch: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Auto-montaje de linterna al pecho cuando el inventario (3 huecos) esta lleno y agarras una linterna del piso (E).
    /// Conserva su bateria exacta y elimina el Pickup en red (Host y Cliente, incluso si el Host esta en vanilla).
    /// </summary>
    [HarmonyPatch(typeof(Pickup), nameof(Pickup.Interact))]
    internal static class PickupAutoMountShoulderPatch
    {
        private static readonly AccessTools.FieldRef<Pickup, PhotonView?> PickupViewRef =
            AccessTools.FieldRefAccess<Pickup, PhotonView?>("m_photonView");
        private static readonly AccessTools.FieldRef<Pickup, ItemInstanceData?> PickupDataRef =
            AccessTools.FieldRefAccess<Pickup, ItemInstanceData?>("instanceData");
        private static readonly AccessTools.FieldRef<Pickup, byte> PickupItemIdRef =
            AccessTools.FieldRefAccess<Pickup, byte>("m_itemID");

        private static int _lastConsumedId;
        private static float _lastConsumedTime;

        private static bool Prefix(Pickup __instance, Player player)
        {
            try
            {
                if (__instance == null || player == null || !player.IsLocal || player.data == null || player.data.dead)
                    return true;
                if (ModConfig.ShoulderFlashlightEnabled == null || !ModConfig.ShoulderFlashlightEnabled.Value)
                    return true;
                if (ShoulderFlashlight.HasMounted)
                    return true;

                // Solo actuar cuando el inventario de 3 huecos esta LLENO
                if (!player.TryGetInventory(out PlayerInventory inv) || inv == null)
                    return true;
                if (inv.TryGetFeeSlot(out _))
                    return true;

                // Comprobar que el objeto sea una linterna (Flashlight)
                Item? item = __instance.itemInstance != null ? __instance.itemInstance.item : null;
                if (item == null)
                    ItemDatabase.TryGetItemFromID(PickupItemIdRef(__instance), out item);
                if (item == null || item.itemObject == null || item.itemObject.GetComponentInChildren<Flashlight>(true) == null)
                    return true;

                int instId = __instance.GetInstanceID();
                if (instId == _lastConsumedId && (Time.unscaledTime - _lastConsumedTime) < 1.5f)
                    return false;
                _lastConsumedId = instId;
                _lastConsumedTime = Time.unscaledTime;

                ItemInstanceData? data = PickupDataRef(__instance);
                PhotonView? pv = PickupViewRef(__instance);

                // Desactivar localmente al instante para impedir doble recogida por spam de E
                __instance.enabled = false;
                if (pv != null && PhotonNetwork.InRoom)
                {
                    pv.RPC("RPC_Remove", RpcTarget.All);
                }
                else
                {
                    UnityEngine.Object.Destroy(__instance.gameObject);
                }

                ShoulderFlashlight.MountDirect(player, item, data);
                return false;
            }
            catch (Exception ex)
            {
                NativeOptionsAudioVideoPlugin.Log.LogWarning($"PickupAutoMountShoulderPatch: {ex.Message}");
                return true;
            }
        }
    }
}
