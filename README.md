# Gorilla Tag Plugin Checker

An original BepInEx plugin for a local Gorilla Tag installation. It lists
loaded BepInEx plugins and inventories `.dll` files in BepInEx's `plugins`
folder. You can compare loaded plugin GUIDs and names, plus DLL filenames and
relative paths and SHA-256 signatures, against lists you configure. Matches
are highlighted in an in-game panel.
The panel also reports local FPS, with adjustable green/yellow thresholds,
English/Spanish text, blue/green/purple/orange theme presets, and a custom RGB
accent color with its hex code.
It can export a text report of the local inventory and load a local signature
catalog from the BepInEx config folder.
This does not inspect other players or infer their mods from usernames.

## Build

Build against your current Gorilla Tag installation with BepInEx 5 installed:

```sh
dotnet build -p:GameDir="/path/to/Steam/steamapps/common/Gorilla Tag"
```

To build and copy the DLL into the selected game's BepInEx plugin folder:

```sh
dotnet build -p:GameDir="/path/to/Steam/steamapps/common/Gorilla Tag" -p:InstallToGame=true
```

On Windows, the default Steam path is usually
`C:\Program Files (x86)\Steam\steamapps\common\Gorilla Tag`. The project
references BepInEx and Unity assemblies directly from the selected install and
checks that the required files exist before compiling. This avoids building
against stale or unrelated Unity assemblies after a game update. The optional
install step is disabled by default; close Gorilla Tag before using it. Without
`InstallToGame=true`, copy
`bin/Debug/netstandard2.0/GorillaTagChecker.dll` into `BepInEx/plugins/`
yourself.

## Use

The panel starts hidden by default so it does not cover the game during
startup; press **F8** or **Insert** to show or hide it. Set
`Display/ShowPanelOnStartup` to `true` in the BepInEx config to show it when the
game starts. The panel content is scrollable so its controls and buttons
remain reachable in shorter windows.
Unchecking the scan option pauses automatic inventory refreshes. **Refresh
now** still starts a one-time file scan, which runs in the background.
Enter known plugin
GUIDs, exact plugin names, DLL filenames/relative paths, and 64-character
SHA-256 hashes, separated by commas or semicolons. Identifier and hash
matching is exact and case-insensitive. The **Export report** button writes a
local inventory to `BepInEx/config/GorillaTagChecker-inventory.txt`, including
plugin metadata and file hashes, so you can create signatures from files you
control. The checker creates
`BepInEx/config/GorillaTagChecker-signatures.txt` if it does not exist. Add
verified signatures there, one per line. Use `menu-` entries to classify a
local plugin or file as a known mod menu:

```text
# Replace these examples with verified values and remove the leading #:
# guid=real-plugin-guid
# name=Exact BepInEx plugin name
# file=relative/path/Plugin.dll
# sha256=64-character-hexadecimal-hash
# menu-guid=verified-menu-plugin-guid
# menu-name=Exact menu plugin name
# menu-file=MenuPlugin.dll
# menu-sha256=64-character-hexadecimal-hash
```

Lines starting with `#` are comments. The catalog reloads when you use
**Refresh now** or when its file changes. The panel also has editable fields
for known menu GUIDs, names, DLL paths, and hashes, so you can configure exact
local menu signatures without editing the catalog. Changes take effect
immediately and save automatically; **Save settings** writes them immediately.
The plugin also ships with a curated built-in catalog of common Gorilla Tag
mod and mod-menu names and DLL filenames. It is an exact-match starter catalog,
not a claim that every mod or every menu is represented. Catalog entries can
match local plugin metadata or local DLL inventory only.
Choose English or Español, select a theme preset, or adjust the custom RGB
sliders; the current accent color is shown as `#RRGGBB`. The FPS threshold
sliders default to green at 60 FPS or higher, yellow at 40-59 FPS, and red
below 40 FPS.

The checker reads metadata from BepInEx's local plugin registry and scans DLL
files present in the local `BepInEx/plugins` directory in the background to
calculate SHA-256 hashes; it never loads or executes those files. A file being present
does not mean it is loaded, and
plugins outside that folder or other players' mods are not detected. It does
not access network data or display other-player outlines. No signature list
for Pixelyth-Menu or ii Stupid Menu is bundled; add verified GUIDs, plugin
names, DLL names, or hashes from your own installation to check for those
exact identifiers. Menu matches are local signature matches, not proof about
another player's installation. The checker cannot see which menu another
player is using: players' private plugin folders are not exposed through the
local plugin registry. This cannot identify every feature contained in a menu
or mods on other players. FPS is measured locally and is not the
headset refresh rate.
Ping, lobby joining/history, and other players' account or mod information
require supported game APIs that this project does not currently have.
The checker does not dismiss Gorilla Tag loading, queue, or connection screens
and does not change player movement or controller input.
