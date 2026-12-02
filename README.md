# QualityOfLifeMod

An easy-to-use **Audio, Camera, Graphics, and Quality-of-Life** mod for **Content Warning**.

Everything is built directly into the game's normal **Settings** menu (`ESC -> Settings`) under **Audio**, **Graphics**, **CAMERA**, and **QoL** — with clear **ON/OFF switches**, helpful **`(?)` explanations** when you hover your mouse over any option, and a one-click **Reset** button.

**Every single feature is optional and can be turned ON or OFF anytime.**  
**Compatible with vanilla lobbies** (you can play with friends who don't have the mod) and **auto-translated into English, Spanish, and Russian** based on your in-game language!  
*(Note: The author does not speak Russian, so the Russian translation was assisted and may contain minor phrasing inaccuracies — feedback is always welcome!)*

---

## What's Included (All Toggleable ON / OFF)

### Audio (`Settings > Audio`)
* **Smoother Volume Sliders (ON/OFF):** Makes the Master, SFX, and Voice volume sliders much smoother and easier to adjust.
* **Microphone Boost, Noise Gate & Anti-Clipping (ON/OFF + Sliders):** Make your voice louder and clearer without harsh distortion or background noise.
* **Anti-Jumpscare Volume Limiter (ON/OFF + Slider):** Automatically softens sudden loud screams, jumpscares, or explosions without making quiet footsteps harder to hear.
* **Quick Mic Mute Key — `M` (ON/OFF + Rebindable in Settings):** Press `M` (or any key you pick right inside `Settings > Audio`) to mute/unmute your mic (both live voice and camera recordings) with a Discord-style sound and a small `MIC MUTED` badge on screen.
* **Auto-Mute Radio & Background Sounds During TV (ON/OFF):** Automatically silences the lobby radio and background noise while watching videos on the TV so you can hear your recordings clearly.
* **Radio Volume, TV Video Volume & Alt-Tab Volume (Sliders):** Adjust radio loudness, control house TV playback volume independently from game SFX, or automatically lower game volume when you Alt-Tab out of the game.
* **Optional On-Screen Helpers (ON/OFF):** Live microphone volume bar and a visual alert when a loud sound happens nearby.
* **Custom Music & Sounds (ON/OFF + `OPEN` / `RELOAD` buttons):** Drop `.mp3`, `.wav`, or `.ogg` files into `CustomAudio/Radio`, `CustomAudio/Soundboard` (shop sound box), or `CustomAudio/SFX` and reload them live without restarting the game.

### Camera & Recording (`Settings > CAMERA`)
* **Higher Recording FPS (`15–60`, default `24`):** Record smoother camera videos up to 60 FPS with normal playback speed and synced audio.
* **Recording Resolution & Video Quality (Selectors):** Choose square recording resolution (`420p` vanilla up to `960p` Ultra) and WebM bitrate quality (`Vanilla`, `Balanced`, `High`, `Ultra`) with fast realtime encoding. *(Tip: higher resolution/quality creates larger clips, so in multiplayer `512p–640p` + `Balanced` gives the best balance between crispness and fast extraction).*
* **Custom Recording Audio (ON/OFF + Sliders):** Choose whether to record your own mic, and adjust your mic volume and game/friends volume inside saved videos separately.
* **Choose Where Videos Are Saved (ON/OFF + `PICK` / `OPEN` buttons):** Save videos directly to your chosen folder instead of cluttering your Desktop, with clean date-and-time filenames. **Important:** Make sure to pick both a **Saved Videos** folder and a **Raw Clips** folder using the `PICK` buttons in `Settings > CAMERA` (if left unassigned on PCs where Windows/OneDrive blocks the default `Videos` folder, the game may show an error when saving).
* **Dedicated Temp Clips Folder & Auto-Cleanup (Keep Clips OFF by default):** Temporary raw clips are stored outside Windows `%TEMP%\Rec` and deleted automatically when you leave a match or close the game. If you turn **Keep Raw Clips on Exit** ON, the mod automatically archives up to the **last 5 videos (max 500 MB)** in `TempClips_Kept` and deletes the oldest one whenever the limit is crossed.
* **Video Machine Extraction Progress Bar (ON/OFF):** Replaces the plain spinner on the Video Extraction Machine with a live progress bar showing real chunk-by-chunk download percentage, clips ready (`X / Y`), current phase (uploading, downloading, stitching), and waiting-for-players status (auto-detects English, Spanish, and Russian).
* **Find-Me Beep Speed (Slider) & Anti-Crash Protection (ON/OFF):** Adjust how fast a dropped camera beeps and prevent camera recording crashes.

### Graphics & Performance (`Settings > Graphics`)
* **One-Click Graphics Presets:** Pick `Original`, `Balanced`, or `Max FPS`, or customize individual sliders.
* **Performance Options (all ON/OFF or Sliders):** Render Scale, FSR 1 upscaling + sharpness, Anti-Aliasing (`Off` / `2x MSAA + FXAA` / `4x MSAA + SMAA` / `8x MSAA + SMAA High`), Disable Shadows, Shadow Distance, Max Lights, Texture Quality, VSync, and Disable Fog.
* **Custom Field of View (`60–115`, default `70`):** Widen or narrow your camera view while keeping the helmet HUD sharp and properly aligned.
* **FPS & GPU Stats Overlay (ON/OFF):** Curved helmet-integrated counter above `STATUS` (auto-adjusts the HUD block downward when enabled and restores vanilla layout when disabled) showing FPS, GPU usage (%), and GPU temperature (°C) on AMD and NVIDIA graphics cards.
* **Easier Slider Typing:** Click the number box next to any slider, type the exact number you want, and press `Enter`.

### Quality of Life (`Settings > QoL`)
* **Lobby-Only Movement Options (ON/OFF + Sliders):** Infinite stamina, faster running, and higher jumping **only while at the house/lobby** (automatically disabled during Old World dives).
* **Lobby Drone Item Rescue (ON/OFF, Host):** If any item (including the Video Camera) falls off the island or under the map at the house, the shop drone delivers it back to you in a crate with its battery and recorded clips intact.
* **Sprint in Any Direction (OFF by default, ON/OFF):** Sprint sideways, diagonally, or backwards while holding Sprint (great for filming monsters while backing up). Improved so holding Sprint while standing still never drains stamina or breaks crouch.
* **Mouse Wheel Inventory Switching (ON/OFF):** Scroll to switch hotbar slots (`1–3`). Automatically pauses while holding the Camera or Soundboard.
* **Shoulder Flashlight — Key `F` (ON/OFF + Rebindable Key + Battery HUD toggle):** Press `F` (or any key you pick in `Settings > QoL`) while holding a flashlight to wear it invisibly centered on your chest (frees an inventory slot, projects only clean light without being blocked by the camera or held items) — or simply press `E` to pick up a flashlight while your 3-slot inventory is full and it will automatically mount to your chest! Tap to turn it ON/OFF, or hold to drop it. Recharges at the house battery station, syncs the light with friends who have the mod (and in Third Person), preserves across saves/exits, and includes a helmet-integrated **Battery HUD badge** next to `INVENTORY` (with a pulsing red/orange low-battery warning below 15%).
* **Third Person Camera — Key `V` (ON/OFF + Rebindable Key + Distance Slider):** Toggle between First Person and a smooth, wall-collision-aware Third Person view anytime (auto-returns to First Person in terminals, spectate, or death).
* **Recover Lost Cameras on Final Day (ON/OFF, Host):** If you lose 1 to 3 cameras with recorded clips by the last day of quota, the shop delivery drone drops all lost cameras inside a crate with their original clips/film preserved so you can extract, watch, and save every video. Includes separate **Count Toward Score** and **Give Money** toggles (both OFF by default, adjustable anytime before inserting the disc into the TV).
* **Real Score Display, Practice Mode & Monster Threat/Points Guide (ON/OFF + `VIEW` button):** Show the exact score next to views (with dynamic Status box sizing), optionally turn ON **Practice Mode** (OFF by default), and open an in-game **Monster & Action Guide** reading live scores, estimated views, **game threat tier / spawn budget cost**, and daily monster wave budgets directly from the game.
* **Reset All Mod Settings (`RESET` button):** Restore every option back to default in one click.

---

## Vanilla Game Bug Fixes (Included Automatically)
In addition to its configurable features, this mod also fixes several long-standing **vanilla Content Warning bugs**:
* **Diving Bell Inner-Edge Oxygen Loss:** In vanilla, the Diving Bell detects players with a centered sphere that curves away from the floor corners, causing your oxygen to keep draining if you stand against the inner walls. Fixed non-invasively using cylindrical detection + wall line-of-sight checks (100% compatible with mods that modify or resize the Diving Bell).
* **TV Black-Screen Freeze on Empty / Interrupted Clips:** In vanilla, if a monster (like Snatcho) makes you drop the camera on the exact frame recording starts, the game creates a 0-byte `output.webm` (`CLIP HAS NO FRAMES!`) that freezes the TV on a black screen (or shows `Failed To Get Video Path` to teammates). Empty, missing, or corrupt clips are now skipped automatically so the full video plays cleanly.
* **Sponsorship Deal Progress Reset After Save Reload:** Fixes a vanilla bug in `NetworkJackass_4` (damage on camera) and `NetworkLongClip_6` where reloading a saved game left internal progress counters at `0`, wiping previously earned deal progress on the next upload.
* **Long Items Getting Trapped Under the Floor:** Prevents long tools (Boom Mic, Shock Stick / Taser, Long Flashlight, Pro Flashlight) from clipping and getting stuck beneath the floor when equipped or aimed downward, popping them cleanly up and forward in front of you.
* **`FAILED TO DELETE TEMP FOLDER` Error & Host Load Freeze:** Replaces vanilla's synchronous temp-folder deletion with lock-resilient background cleanup so slow drives or Windows Explorer / NVIDIA Overlay file locks never freeze loading or show an error popup.
* **Camera StopRecording / OnDestroy Crashes:** Guards dropped or broken cameras against null-reference exceptions that can crash the recorder or freeze the Video Extraction Machine.
* **3D Voice Doppler Pitch Warping:** Disables Unity's default 3D audio Doppler shift on player voices so fast movement or ragdoll jitter never distorts voice pitch.
* **Negative Flashlight Battery Drain:** Clamps flashlight battery charge so drained flashlights left ON never go below `0%`.

---

## Mod Compatibility & Modpacks
Designed to serve as a clean, conflict-free base QoL mod alongside other mods:
* **Unique Settings Tab IDs (`42801` / `42802`)** so custom tabs never collide with other settings mods.
* **Automatic Soft-Compatibility (`Chainloader` detection):** If a standalone `VideoProgress` or `TrueScore` mod is already installed in your modpack, this mod automatically yields those overlays to prevent visual overlap.
* **Individual ON/OFF Toggles:** Every single feature can be turned off individually if you prefer a dedicated mod for that specific mechanic.

### What This Mod Does NOT Touch (Safe With Other Mods)
So you know at a glance which mod categories are naturally compatible:
* **Items, Tools & Shop Database:** Never overrides `ItemDatabase`, shop prices, or item IDs — works with custom item and shop mods.
* **Monsters, AI, Spawns & Map Generation:** Never modifies monster behavior, spawns, loot tables, or map layouts — works with custom monster, map, and difficulty mods.
* **Player Count / Lobby Size:** Never restricts lobby size — works with `MorePlayers` / bigger lobby mods.
* **Cosmetics, Hats, Visor Faces & Emotes:** Never touches character customization or face mods.
* **Old World Survival Balance:** Health, oxygen, stamina, damage, and quota formulas remain 100% vanilla in the Old World (lobby movement sliders only apply on Surface).
* **Vanilla Network Protocol:** Fully vanilla-compatible — friends without the mod can join and play normally.

### Playing With Vanilla Friends (What Works & Limitations)
You can freely join vanilla lobbies or host for vanilla friends without crashes or version mismatches, with a few natural vanilla-client limitations:
* **Camera Recording Quality in Multiplayer (applies to both modded & vanilla lobbies):** Content Warning enforces a hardcoded **60-second clip transfer timeout** over Steam P2P. In **Solo**, `960p + 60 FPS + Ultra (4500 kbps)` works great. In **Multiplayer**, clips at `960p + 60 FPS + Ultra` can reach 20–30 MB each and trigger `Extraction Failed` (timeout) — use **`512p–640p` + `24–30 FPS` + `Balanced (800 kbps)`** for sharp, fast, reliable multiplayer extraction (even with vanilla friends!).
* **Shoulder Flashlight Beam Visibility:** Friends **with this mod** see your centered chest light beam ON/OFF in real time. **Vanilla friends** will not see the beam (because the mod frees your vanilla inventory slot to avoid floating/glitching items on vanilla clients).
* **Host-Only Features:** `Lobby Drone Item Rescue` and `Recover Lost Cameras on Final Day` only run when **you are the Host** (if a vanilla friend hosts, vanilla lobby rules apply).
* **Custom Audio (Radio / Soundboard / SFX):** Only players with the mod and matching files in `CustomAudio/` hear custom clips.
* **Works 100% Client-Side in Vanilla Lobbies:** Graphics/FSR/FOV, Curved FPS/GPU HUD, Quick Mic Mute (`M`), Mic Boost/Noise Gate, Anti-Jumpscare Limiter, TV Volume, Third Person (`V`), Mouse Wheel Hotbar, Real Score HUD, Monster Threat Guide, and the Extraction Machine Progress Bar all work seamlessly even if everyone else is vanilla.

### Tested Compatible Mods
* `BepInExPack` — *BepInEx*
* `Official BepInEx ConfigurationManager` — *Azumatt*
* `CW Climb Again (Legacy Colliders)` — *KakumbaTeam*

---

## Installation
1. Install **BepInExPack** for Content Warning.
2. Install this mod using Thunderstore Mod Manager / r2modman.
3. Launch the game and open **`ESC -> Settings`** to turn on or adjust whatever you like.

---

## Transparency Note (Native Windows APIs)
For players and Thunderstore reviewers, this mod is 100% unobfuscated, makes **zero external network requests**, and does not use `System.Diagnostics.Process` or dynamic assembly loading. The only two native Windows interop usages are strictly local and optional:
* **`atiadlxx.dll` / `nvml.dll` (`GpuMonitor.cs`):** Read-only local GPU usage (%) and temperature (°C) queries for the optional FPS/GPU HUD overlay.
* **`shell32.dll` / `user32.dll` (`FolderPicker.cs`):** Opens the standard Windows `IFileOpenDialog` folder chooser when clicking `PICK` in `Settings > CAMERA`.
