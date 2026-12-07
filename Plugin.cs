using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;

namespace GorillaTagChecker;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BaseUnityPlugin
{
    private const string PluginGuid = "com.gorillatagchecker.local";
    private const string PluginName = "Gorilla Tag Plugin Checker";
    private const string PluginVersion = "1.0.0";
    private const int RefreshIntervalSeconds = 30;
    private const string SignatureCatalogFileName = "GorillaTagChecker-signatures.txt";
    private static readonly string[] ThemeIds = { "Blue", "Green", "Purple", "Orange", "Custom" };
    private static readonly string[] BuiltInModNames =
    {
        "Bark",
        "ComputerInterface",
        "Gorilla Cosmetics",
        "GorillaShirts",
        "GorillaWatch",
        "Grate",
        "Monke Map Loader",
        "Monke Mod Manager",
        "Monke Music",
        "Utilla"
    };
    private static readonly string[] BuiltInModFiles =
    {
        "Bark.dll",
        "GorillaCosmetics.dll",
        "GorillaShirts.dll",
        "GorillaWatch.dll",
        "Grate.dll",
        "MonkeMapLoader.dll",
        "MonkeMusic.dll",
        "Utilla.dll"
    };
    private static readonly string[] BuiltInMenuNames =
    {
        "Banana OS",
        "Banana Menu",
        "Darkest Menu",
        "iiMenu",
        "ii Stupid Menu",
        "ii's Stupid Menu",
        "Kirp Menu",
        "Pixelyth Menu",
        "Pixelyth-Menu",
        "PowerMod Menu",
        "Stupid Menu",
        "Template Menu",
        "V Menu"
    };
    private static readonly string[] BuiltInMenuFiles =
    {
        "BananaMenu.dll",
        "DarkestMenu.dll",
        "iiMenu.dll",
        "iiStupidMenu.dll",
        "KirpMenu.dll",
        "PixelythMenu.dll",
        "PowerModMenu.dll",
        "StupidMenu.dll",
        "TemplateMenu.dll",
        "VMenu.dll"
    };

    private ConfigEntry<bool> _scanEnabled = null!;
    private ConfigEntry<bool> _panelEnabled = null!;
    private ConfigEntry<string> _knownPluginGuids = null!;
    private ConfigEntry<string> _knownPluginNames = null!;
    private ConfigEntry<string> _knownPluginFiles = null!;
    private ConfigEntry<string> _knownDllSha256 = null!;
    private ConfigEntry<string> _knownMenuGuids = null!;
    private ConfigEntry<string> _knownMenuNames = null!;
    private ConfigEntry<string> _knownMenuFiles = null!;
    private ConfigEntry<string> _knownMenuSha256 = null!;
    private ConfigEntry<int> _greenFpsThreshold = null!;
    private ConfigEntry<int> _yellowFpsThreshold = null!;
    private ConfigEntry<string> _language = null!;
    private ConfigEntry<string> _themePreset = null!;
    private ConfigEntry<int> _accentRed = null!;
    private ConfigEntry<int> _accentGreen = null!;
    private ConfigEntry<int> _accentBlue = null!;
    private readonly HashSet<string> _knownGuids = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _knownNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _knownFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _knownHashes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _knownMenuGuidsParsed = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _knownMenuNamesParsed = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _knownMenuFilesParsed = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _knownMenuHashesParsed = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _catalogGuids = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _catalogNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _catalogFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _catalogHashes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _catalogMenuGuids = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _catalogMenuNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _catalogMenuFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _catalogMenuHashes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FileHashCacheEntry> _fileHashCache =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly List<PluginRecord> _loadedPlugins = new();
    private readonly List<InstalledFileRecord> _installedFiles = new();
    private Task<FileScanResult>? _fileScanTask;
    private Vector2 _scrollPosition;
    private Rect _windowRect = new(24, 24, 620, 720);
    private float _nextRefresh;
    private float _fpsSampleDuration;
    private int _fpsSampleFrames;
    private int _currentFps;
    private bool _hasFpsSample;
    private string _reportStatus = string.Empty;
    private string _actionStatus = string.Empty;
    private string _signatureCatalogStatus = string.Empty;
    private int _invalidHashCount;
    private int _invalidMenuHashCount;
    private int _signatureCatalogEntryCount;
    private int _builtInCatalogEntryCount;
    private long _signatureCatalogLastWriteTicks = -1;
    private bool _settingsDirty;
    private float _settingsSaveTime;
    private bool _showScanCompletionStatus;

    private void Awake()
    {
        _scanEnabled = Config.Bind(
            "Detection",
            "ScanEnabled",
            true,
            "Check locally loaded BepInEx plugins and DLL files in the plugins folder.");
        _panelEnabled = Config.Bind(
            "Display",
            "ShowPanelOnStartup",
            false,
            "Show the checker panel on startup. Press F8 or Insert to toggle it in game.");
        _knownPluginGuids = Config.Bind(
            "Detection",
            "KnownPluginGuids",
            string.Empty,
            "Comma- or semicolon-separated BepInEx plugin GUIDs to match.");
        _knownPluginNames = Config.Bind(
            "Detection",
            "KnownPluginNames",
            string.Empty,
            "Comma- or semicolon-separated exact BepInEx plugin names to match.");
        _knownPluginFiles = Config.Bind(
            "Detection",
            "KnownPluginFiles",
            string.Empty,
            "Comma- or semicolon-separated DLL filenames or relative plugin-folder paths to match.");
        _knownDllSha256 = Config.Bind(
            "Detection",
            "KnownDllSha256",
            string.Empty,
            "Comma- or semicolon-separated SHA-256 hashes of DLL files to match.");
        _knownMenuGuids = Config.Bind(
            "Detection",
            "KnownMenuGuids",
            string.Empty,
            "Exact plugin GUIDs identifying known menus on this computer.");
        _knownMenuNames = Config.Bind(
            "Detection",
            "KnownMenuNames",
            string.Empty,
            "Exact plugin names identifying known menus on this computer.");
        _knownMenuFiles = Config.Bind(
            "Detection",
            "KnownMenuFiles",
            string.Empty,
            "Exact DLL filenames or relative paths identifying known menus on this computer.");
        _knownMenuSha256 = Config.Bind(
            "Detection",
            "KnownMenuSha256",
            string.Empty,
            "SHA-256 hashes identifying known menu DLL files on this computer.");
        _greenFpsThreshold = Config.Bind(
            "Display",
            "GreenFpsThreshold",
            60,
            new ConfigDescription("Minimum local FPS shown in green.", new AcceptableValueRange<int>(40, 144)));
        _yellowFpsThreshold = Config.Bind(
            "Display",
            "YellowFpsThreshold",
            40,
            new ConfigDescription("Minimum local FPS shown in yellow; lower values are red.", new AcceptableValueRange<int>(1, 143)));
        _language = Config.Bind(
            "Display",
            "Language",
            "English",
            "Panel language. Supported values: English or Español.");
        _themePreset = Config.Bind(
            "Display",
            "Theme",
            "Custom",
            "Panel theme preset. Supported values: Blue, Green, Purple, Orange, or Custom.");
        _accentRed = Config.Bind(
            "Display",
            "AccentRed",
            65,
            new ConfigDescription("Red channel of the panel accent color.", new AcceptableValueRange<int>(0, 255)));
        _accentGreen = Config.Bind(
            "Display",
            "AccentGreen",
            125,
            new ConfigDescription("Green channel of the panel accent color.", new AcceptableValueRange<int>(0, 255)));
        _accentBlue = Config.Bind(
            "Display",
            "AccentBlue",
            220,
            new ConfigDescription("Blue channel of the panel accent color.", new AcceptableValueRange<int>(0, 255)));

        ParseKnownGuids();
        ParseKnownNames();
        ParseKnownFiles();
        ParseKnownHashes();
        ParseKnownMenuGuids();
        ParseKnownMenuNames();
        ParseKnownMenuFiles();
        ParseKnownMenuHashes();
        NormalizeFpsThresholds();
        EnsureSignatureCatalogExists();
        RefreshInventory(forceCatalogReload: false, showStatus: false);
        Logger.LogInfo($"{PluginName} loaded. F8 or Insert toggles the local check panel.");
    }

    private void Update()
    {
        UpdateFpsSample();
        CompleteFileScan();

        if (Input.GetKeyDown(KeyCode.F8) || Input.GetKeyDown(KeyCode.Insert))
        {
            _panelEnabled.Value = !_panelEnabled.Value;
            SaveSettings();
        }

        if (_settingsDirty && Time.unscaledTime >= _settingsSaveTime)
        {
            SaveSettings();
        }

        if (_scanEnabled.Value && Time.unscaledTime >= _nextRefresh)
        {
            RefreshInventory();
        }
    }

    private void OnGUI()
    {
        if (!_panelEnabled.Value)
        {
            return;
        }

        Color previousBackgroundColor = GUI.backgroundColor;
        GUI.backgroundColor = GetAccentColor();
        _windowRect = GUI.Window(
            84612,
            _windowRect,
            DrawWindow,
            Text(PluginName, "Comprobador de mods de Gorilla Tag"));
        GUI.backgroundColor = previousBackgroundColor;
    }

    private void DrawWindow(int windowId)
    {
        GUILayout.BeginVertical();
        _scrollPosition = GUILayout.BeginScrollView(_scrollPosition, GUILayout.ExpandHeight(true));

        DrawAppearanceSettings();

        bool scanEnabled = GUILayout.Toggle(
            _scanEnabled.Value,
            Text("Scan local BepInEx plugin inventory", "Analizar plugins BepInEx locales"));
        if (scanEnabled != _scanEnabled.Value)
        {
            _scanEnabled.Value = scanEnabled;
            MarkSettingsDirty();
            if (scanEnabled)
            {
                _nextRefresh = Time.unscaledTime;
            }
        }

        DrawPerformanceSettings();
        GUILayout.Label(Text(
            "Known plugin GUIDs (separate with commas or semicolons):",
            "GUIDs de plugins conocidos (separados por comas o punto y coma):"));

        string updatedGuids = GUILayout.TextField(_knownPluginGuids.Value, 256);
        if (!string.Equals(updatedGuids, _knownPluginGuids.Value, StringComparison.Ordinal))
        {
            _knownPluginGuids.Value = updatedGuids;
            ParseKnownGuids();
            RebuildMatchStates();
            MarkSettingsDirty();
        }

        GUILayout.Label(Text(
            "Known plugin names (exact match, separate with commas or semicolons):",
            "Nombres exactos de plugins conocidos (separados por comas o punto y coma):"));
        string updatedNames = GUILayout.TextField(_knownPluginNames.Value, 512);
        if (!string.Equals(updatedNames, _knownPluginNames.Value, StringComparison.Ordinal))
        {
            _knownPluginNames.Value = updatedNames;
            ParseKnownNames();
            RebuildMatchStates();
            MarkSettingsDirty();
        }

        GUILayout.Label(Text(
            "Known DLL filenames or relative paths (exact match):",
            "Nombres de DLL o rutas relativas exactas:"));
        string updatedFiles = GUILayout.TextField(_knownPluginFiles.Value, 256);
        if (!string.Equals(updatedFiles, _knownPluginFiles.Value, StringComparison.Ordinal))
        {
            _knownPluginFiles.Value = updatedFiles;
            ParseKnownFiles();
            RebuildMatchStates();
            MarkSettingsDirty();
        }

        GUILayout.Label(Text(
            "Known DLL SHA-256 hashes (64 hex characters each):",
            "Hashes SHA-256 de DLL conocidas (64 caracteres hexadecimales cada uno):"));
        string updatedHashes = GUILayout.TextField(_knownDllSha256.Value, 4096);
        if (!string.Equals(updatedHashes, _knownDllSha256.Value, StringComparison.Ordinal))
        {
            _knownDllSha256.Value = updatedHashes;
            ParseKnownHashes();
            RebuildMatchStates();
            MarkSettingsDirty();
        }
        if (_invalidHashCount > 0)
        {
            GUILayout.Label(Text(
                $"Ignored {_invalidHashCount} invalid SHA-256 value(s); each must contain 64 hex characters.",
                $"Se ignoraron {_invalidHashCount} hashes SHA-256 no válidos; cada uno debe tener 64 caracteres hexadecimales."));
        }
        DrawMenuSignatureSettings();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(Text("Save settings", "Guardar ajustes")))
        {
            SaveSettings();
        }

        if (GUILayout.Button(Text("Refresh now", "Actualizar ahora")))
        {
            RefreshInventory(forceCatalogReload: true, showStatus: true);
        }

        if (GUILayout.Button(Text("Export report", "Exportar informe")))
        {
            ExportInventoryReport();
        }

        if (GUILayout.Button(Text("Hide (F8 or Insert to reopen)", "Ocultar (F8 o Insert para mostrar)")))
        {
            _panelEnabled.Value = false;
            SaveSettings();
        }
        GUILayout.EndHorizontal();
        GUILayout.Label(Text(
            "Changes apply immediately and are saved automatically.",
            "Los cambios se aplican de inmediato y se guardan automáticamente."));

        if (!string.IsNullOrEmpty(_actionStatus))
        {
            GUILayout.Label(_actionStatus);
        }

        int pluginMatchCount = _loadedPlugins.Count(plugin => plugin.IsMatch);
        int fileMatchCount = _installedFiles.Count(file => file.IsMatch);
        int menuPluginMatchCount = _loadedPlugins.Count(plugin => plugin.MenuMatch);
        int menuFileMatchCount = _installedFiles.Count(file => file.MenuMatch);
        GUILayout.Label(Text(
            $"Loaded plugins: {_loadedPlugins.Count} ({pluginMatchCount} matched)",
            $"Plugins cargados: {_loadedPlugins.Count} ({pluginMatchCount} coincidencias)"));
        GUILayout.Label(Text(
            $"DLL files in BepInEx/plugins: {_installedFiles.Count} ({fileMatchCount} matched)",
            $"Archivos DLL en BepInEx/plugins: {_installedFiles.Count} ({fileMatchCount} coincidencias)"));
        if (_fileScanTask != null)
        {
            GUILayout.Label(Text(
                "Scanning local plugin files in the background...",
                "Analizando archivos de plugins locales en segundo plano..."));
        }
        GUILayout.Label(Text(
            $"Known menu signatures: {menuPluginMatchCount} loaded plugins, {menuFileMatchCount} files",
            $"Firmas de menús conocidas: {menuPluginMatchCount} plugins cargados, {menuFileMatchCount} archivos"));
        GUILayout.Label(Text(
            $"Signature catalog: {_signatureCatalogEntryCount} local + {_builtInCatalogEntryCount} built-in entries",
            $"Catálogo de firmas: {_signatureCatalogEntryCount} locales + {_builtInCatalogEntryCount} integradas"));
        GUILayout.Label(Text(
            $"Catalog file: BepInEx/config/{SignatureCatalogFileName}",
            $"Archivo del catálogo: BepInEx/config/{SignatureCatalogFileName}"));
        if (!string.IsNullOrEmpty(_signatureCatalogStatus))
        {
            GUILayout.Label(_signatureCatalogStatus);
        }
        GUILayout.Label(Text(
            "LOCAL INVENTORY ONLY — other players' plugin folders are not accessible.",
            "SOLO INVENTARIO LOCAL — no se puede acceder a las carpetas de plugins de otros jugadores."));
        if (!string.IsNullOrEmpty(_reportStatus))
        {
            GUILayout.Label(_reportStatus);
        }

        if (!_scanEnabled.Value)
        {
            GUILayout.Label(Text(
                "Scanning is paused; the last inventory is still shown.",
                "El análisis está pausado; se muestra el último inventario."));
        }
        else if (_loadedPlugins.Count == 0 && _installedFiles.Count == 0)
        {
            GUILayout.Label(Text(
                "No loaded plugins or DLL files were found in the BepInEx plugins folder.",
                "No se encontraron plugins cargados ni archivos DLL en la carpeta de plugins de BepInEx."));
        }
        else
        {
            GUILayout.Label(Text("LOADED PLUGINS", "PLUGINS CARGADOS"));
            foreach (PluginRecord plugin in _loadedPlugins)
            {
                DrawPluginRow(plugin);
            }

            GUILayout.Label(Text("DLL FILES (presence does not mean loaded)", "ARCHIVOS DLL (su presencia no significa que estén cargados)"));
            foreach (InstalledFileRecord file in _installedFiles)
            {
                DrawFileRow(file);
            }
        }
        GUILayout.EndScrollView();

        GUILayout.EndVertical();
        GUI.DragWindow(new Rect(0, 0, 10000, 24));
    }

    private void DrawAppearanceSettings()
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label(Text("Language", "Idioma"));

        int selectedLanguage = IsSpanish ? 1 : 0;
        int nextLanguage = GUILayout.Toolbar(selectedLanguage, new[] { "English", "Español" });
        string language = nextLanguage == 1 ? "Español" : "English";
        if (!string.Equals(_language.Value, language, StringComparison.Ordinal))
        {
            _language.Value = language;
            MarkSettingsDirty();
        }

        GUILayout.Label(Text("Theme", "Tema"));
        string[] themeLabels =
        {
            Text("Blue", "Azul"),
            Text("Green", "Verde"),
            Text("Purple", "Morado"),
            Text("Orange", "Naranja"),
            Text("Custom", "Personalizado")
        };
        int currentTheme = GetThemeIndex(_themePreset.Value);
        int selectedTheme = GUILayout.Toolbar(currentTheme, themeLabels);
        if (selectedTheme != currentTheme)
        {
            ApplyTheme(ThemeIds[selectedTheme]);
        }

        bool colorChanged = DrawColorChannel(Text("Red", "Rojo"), _accentRed);
        colorChanged |= DrawColorChannel(Text("Green", "Verde"), _accentGreen);
        colorChanged |= DrawColorChannel(Text("Blue", "Azul"), _accentBlue);
        if (colorChanged)
        {
            _themePreset.Value = "Custom";
            MarkSettingsDirty();
        }

        Color accent = GetAccentColor();
        string colorCode = $"#{_accentRed.Value:X2}{_accentGreen.Value:X2}{_accentBlue.Value:X2}";
        GUILayout.Label($"{Text("Panel accent color", "Color de acento del panel")}: {colorCode}");
        Color oldColor = GUI.color;
        GUI.color = accent;
        GUILayout.Label(Text("Preview: Gorilla Tag Checker", "Vista previa: Comprobador de Gorilla Tag"));
        GUI.color = oldColor;
        GUILayout.EndVertical();
    }

    private int GetThemeIndex(string theme)
    {
        for (int i = 0; i < ThemeIds.Length; i++)
        {
            if (string.Equals(theme, ThemeIds[i], StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return 0;
    }

    private void ApplyTheme(string theme)
    {
        _themePreset.Value = theme;
        switch (theme)
        {
            case "Green":
                _accentRed.Value = 55;
                _accentGreen.Value = 160;
                _accentBlue.Value = 105;
                break;
            case "Purple":
                _accentRed.Value = 145;
                _accentGreen.Value = 85;
                _accentBlue.Value = 200;
                break;
            case "Orange":
                _accentRed.Value = 220;
                _accentGreen.Value = 115;
                _accentBlue.Value = 45;
                break;
            case "Custom":
                break;
            default:
                _themePreset.Value = "Blue";
                _accentRed.Value = 65;
                _accentGreen.Value = 125;
                _accentBlue.Value = 220;
                break;
        }

        MarkSettingsDirty();
    }

    private static bool DrawColorChannel(string label, ConfigEntry<int> channel)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label($"{label}: {channel.Value}", GUILayout.Width(100));
        int nextValue = Mathf.RoundToInt(GUILayout.HorizontalSlider(channel.Value, 0, 255));
        bool changed = nextValue != channel.Value;
        if (nextValue != channel.Value)
        {
            channel.Value = nextValue;
        }
        GUILayout.EndHorizontal();
        return changed;
    }

    private void DrawMenuSignatureSettings()
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label(Text(
            "Known menu signatures (exact matches on this computer):",
            "Firmas de menús conocidas (coincidencias exactas en este equipo):"));
        DrawSignatureField(
            Text("Menu plugin GUIDs:", "GUIDs de plugins de menú:"),
            _knownMenuGuids,
            ParseKnownMenuGuids,
            512);
        DrawSignatureField(
            Text("Menu plugin names:", "Nombres de plugins de menú:"),
            _knownMenuNames,
            ParseKnownMenuNames,
            512);
        DrawSignatureField(
            Text("Menu DLL filenames or relative paths:", "Nombres o rutas de DLL de menú:"),
            _knownMenuFiles,
            ParseKnownMenuFiles,
            512);
        DrawSignatureField(
            Text("Menu DLL SHA-256 hashes:", "Hashes SHA-256 de DLL de menú:"),
            _knownMenuSha256,
            ParseKnownMenuHashes,
            4096);
        if (_invalidMenuHashCount > 0)
        {
            GUILayout.Label(Text(
                $"Ignored {_invalidMenuHashCount} invalid menu SHA-256 value(s).",
                $"Se ignoraron {_invalidMenuHashCount} hashes SHA-256 de menú no válidos."));
        }
        GUILayout.EndVertical();
    }

    private void DrawSignatureField(string label, ConfigEntry<string> setting, Action parse, int maxLength)
    {
        GUILayout.Label(label);
        string updatedValue = GUILayout.TextField(setting.Value, maxLength);
        if (string.Equals(updatedValue, setting.Value, StringComparison.Ordinal))
        {
            return;
        }

        setting.Value = updatedValue;
        parse();
        RebuildMatchStates();
        MarkSettingsDirty();
    }

    private void DrawPerformanceSettings()
    {
        GUILayout.BeginVertical(GUI.skin.box);
        Color previousColor = GUI.color;
        if (_hasFpsSample)
        {
            GUI.color = GetFpsColor(_currentFps);
            GUILayout.Label(Text($"Local FPS: {_currentFps}", $"FPS local: {_currentFps}"));
        }
        else
        {
            GUILayout.Label(Text("Local FPS: measuring...", "FPS local: midiendo..."));
        }
        GUI.color = previousColor;

        GUILayout.Label(Text(
            $"Green at or above (FPS): {_greenFpsThreshold.Value}",
            $"Verde desde (FPS): {_greenFpsThreshold.Value}"));
        int greenThreshold = Mathf.RoundToInt(
            GUILayout.HorizontalSlider(_greenFpsThreshold.Value, 40, 144));
        if (greenThreshold != _greenFpsThreshold.Value)
        {
            _greenFpsThreshold.Value = greenThreshold;
            NormalizeFpsThresholds();
            MarkSettingsDirty();
        }

        GUILayout.Label(Text(
            $"Yellow at or above (FPS): {_yellowFpsThreshold.Value}",
            $"Amarillo desde (FPS): {_yellowFpsThreshold.Value}"));
        int yellowThreshold = Mathf.RoundToInt(
            GUILayout.HorizontalSlider(_yellowFpsThreshold.Value, 1, Math.Max(1, _greenFpsThreshold.Value - 1)));
        if (yellowThreshold != _yellowFpsThreshold.Value)
        {
            _yellowFpsThreshold.Value = yellowThreshold;
            MarkSettingsDirty();
        }

        GUILayout.Label(Text(
            "Ping and headset refresh rate are unavailable without a supported game API.",
            "Ping y frecuencia del visor no disponibles sin una API compatible del juego."));
        GUILayout.EndVertical();
    }

    private bool IsSpanish => string.Equals(_language.Value, "Español", StringComparison.OrdinalIgnoreCase);

    private string Text(string english, string spanish)
    {
        return IsSpanish ? spanish : english;
    }

    private Color GetAccentColor()
    {
        return new Color(
            _accentRed.Value / 255f,
            _accentGreen.Value / 255f,
            _accentBlue.Value / 255f);
    }

    private void UpdateFpsSample()
    {
        float frameDuration = Time.unscaledDeltaTime;
        if (frameDuration <= 0f)
        {
            return;
        }

        _fpsSampleDuration += frameDuration;
        _fpsSampleFrames++;
        if (_fpsSampleDuration >= 1f)
        {
            _currentFps = Mathf.RoundToInt(_fpsSampleFrames / _fpsSampleDuration);
            _hasFpsSample = true;
            _fpsSampleDuration = 0f;
            _fpsSampleFrames = 0;
        }
    }

    private Color GetFpsColor(int fps)
    {
        if (fps >= _greenFpsThreshold.Value)
        {
            return new Color(0.45f, 0.9f, 0.45f);
        }

        if (fps >= _yellowFpsThreshold.Value)
        {
            return new Color(1f, 0.85f, 0.3f);
        }

        return new Color(1f, 0.45f, 0.4f);
    }

    private void NormalizeFpsThresholds()
    {
        _greenFpsThreshold.Value = Mathf.Clamp(_greenFpsThreshold.Value, 40, 144);
        _yellowFpsThreshold.Value = Mathf.Clamp(
            _yellowFpsThreshold.Value,
            1,
            Math.Max(1, _greenFpsThreshold.Value - 1));
    }

    private void DrawPluginRow(PluginRecord plugin)
    {
        Color previousColor = GUI.color;
        GUI.color = plugin.IsMatch
            ? new Color(0.78f, 1f, 0.78f)
            : Color.white;

        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label($"{GetPluginMatchLabel(plugin)} {plugin.Name}");
        GUILayout.Label(Text(
            $"GUID: {plugin.Guid}  |  Version: {plugin.Version}",
            $"GUID: {plugin.Guid}  |  Versión: {plugin.Version}"));
        GUILayout.EndVertical();

        GUI.color = previousColor;
    }

    private void DrawFileRow(InstalledFileRecord file)
    {
        Color previousColor = GUI.color;
        GUI.color = file.IsMatch
            ? new Color(0.78f, 1f, 0.78f)
            : Color.white;

        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.Label($"{GetFileMatchLabel(file)} {file.RelativePath}");
        GUILayout.EndVertical();

        GUI.color = previousColor;
    }

    private string GetPluginMatchLabel(PluginRecord plugin)
    {
        if (plugin.MenuGuidMatch && plugin.MenuNameMatch)
        {
            return Text("[KNOWN MENU: GUID + NAME]", "[MENÚ CONOCIDO: GUID + NOMBRE]");
        }

        if (plugin.MenuGuidMatch)
        {
            return Text("[KNOWN MENU GUID]", "[GUID DE MENÚ CONOCIDO]");
        }

        if (plugin.MenuNameMatch)
        {
            return Text("[KNOWN MENU NAME]", "[NOMBRE DE MENÚ CONOCIDO]");
        }

        if (plugin.GuidMatch && plugin.NameMatch)
        {
            return Text("[GUID + NAME MATCH]", "[COINCIDEN GUID Y NOMBRE]");
        }

        if (plugin.GuidMatch)
        {
            return Text("[GUID MATCH]", "[COINCIDE GUID]");
        }

        return plugin.NameMatch
            ? Text("[NAME MATCH]", "[COINCIDE NOMBRE]")
            : Text("[no match]", "[sin coincidencia]");
    }

    private string GetFileMatchLabel(InstalledFileRecord file)
    {
        if (file.MenuPathMatch && file.MenuHashMatch)
        {
            return Text("[KNOWN MENU: PATH + SHA-256]", "[MENÚ CONOCIDO: RUTA + SHA-256]");
        }

        if (file.MenuPathMatch)
        {
            return Text("[KNOWN MENU FILE]", "[ARCHIVO DE MENÚ CONOCIDO]");
        }

        if (file.MenuHashMatch)
        {
            return Text("[KNOWN MENU HASH]", "[HASH DE MENÚ CONOCIDO]");
        }

        if (file.PathMatch && file.HashMatch)
        {
            return Text("[PATH + SHA-256 MATCH]", "[COINCIDEN RUTA Y SHA-256]");
        }

        if (file.HashMatch)
        {
            return Text("[SHA-256 MATCH]", "[COINCIDE SHA-256]");
        }

        return file.PathMatch
            ? Text("[FILE MATCH]", "[COINCIDE ARCHIVO]")
            : Text("[file]", "[archivo]");
    }

    private void ParseKnownGuids()
    {
        ParseList(_knownPluginGuids.Value, _knownGuids);
    }

    private void ParseKnownNames()
    {
        ParseList(_knownPluginNames.Value, _knownNames);
    }

    private void ParseKnownFiles()
    {
        ParseList(_knownPluginFiles.Value, _knownFiles);
    }

    private void ParseKnownHashes()
    {
        _knownHashes.Clear();
        _invalidHashCount = 0;
        foreach (string value in _knownDllSha256.Value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!TryNormalizeSha256(value, out string hash))
            {
                _invalidHashCount++;
                continue;
            }

            _knownHashes.Add(hash);
        }
    }

    private void ParseKnownMenuGuids()
    {
        ParseList(_knownMenuGuids.Value, _knownMenuGuidsParsed);
    }

    private void ParseKnownMenuNames()
    {
        ParseList(_knownMenuNames.Value, _knownMenuNamesParsed);
    }

    private void ParseKnownMenuFiles()
    {
        _knownMenuFilesParsed.Clear();
        foreach (string value in _knownMenuFiles.Value.Split(
            new[] { ',', ';' },
            StringSplitOptions.RemoveEmptyEntries))
        {
            string path = NormalizeCatalogPath(value);
            if (path.Length > 0)
            {
                _knownMenuFilesParsed.Add(path);
            }
        }
    }

    private void ParseKnownMenuHashes()
    {
        _knownMenuHashesParsed.Clear();
        _invalidMenuHashCount = 0;
        foreach (string value in _knownMenuSha256.Value.Split(
            new[] { ',', ';' },
            StringSplitOptions.RemoveEmptyEntries))
        {
            if (!TryNormalizeSha256(value, out string hash))
            {
                _invalidMenuHashCount++;
                continue;
            }

            _knownMenuHashesParsed.Add(hash);
        }
    }

    private static void ParseList(string value, HashSet<string> destination)
    {
        destination.Clear();
        foreach (string item in value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string identifier = item.Trim();
            if (identifier.Length > 0)
            {
                destination.Add(identifier);
            }
        }
    }

    private string SignatureCatalogPath => Path.Combine(Paths.ConfigPath, SignatureCatalogFileName);

    private void EnsureSignatureCatalogExists()
    {
        string catalogPath = SignatureCatalogPath;
        if (File.Exists(catalogPath))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Paths.ConfigPath);
            string template = string.Join(
                Environment.NewLine,
                "# Local mod signatures. Add verified entries; this file does not scan other players.",
                "# Supported forms: guid=<plugin-guid>, name=<plugin-name>, file=<dll-name-or-relative-path>,",
                "#                 sha256=<64 hexadecimal characters>, menu-guid=<guid>, menu-name=<name>,",
                "#                 menu-file=<dll-name-or-relative-path>, menu-sha256=<64 hexadecimal characters>",
                "# One entry per line. Lines beginning with # are comments.",
                string.Empty);
            File.WriteAllText(catalogPath, template, Encoding.UTF8);
        }
        catch (UnauthorizedAccessException exception)
        {
            _signatureCatalogStatus = Text(
                "Could not create the signature catalog; access was denied.",
                "No se pudo crear el catálogo de firmas: acceso denegado.");
            Logger.LogWarning($"Could not create local signature catalog: {exception.Message}");
        }
        catch (IOException exception)
        {
            _signatureCatalogStatus = Text(
                "Could not create the signature catalog; see the BepInEx log.",
                "No se pudo crear el catálogo de firmas; consulta el registro de BepInEx.");
            Logger.LogWarning($"Could not create local signature catalog: {exception.Message}");
        }
    }

    private void LoadSignatureCatalog(bool force)
    {
        string catalogPath = SignatureCatalogPath;
        if (!File.Exists(catalogPath))
        {
            _signatureCatalogStatus = Text(
                $"Signature catalog not found: {catalogPath}",
                $"No se encontró el catálogo de firmas: {catalogPath}");
            return;
        }

        FileInfo catalogInfo = new(catalogPath);
        long lastWriteTicks = catalogInfo.LastWriteTimeUtc.Ticks;
        if (!force && lastWriteTicks == _signatureCatalogLastWriteTicks)
        {
            return;
        }

        HashSet<string> guids = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> hashes = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> menuGuids = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> menuNames = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> menuFiles = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> menuHashes = new(StringComparer.OrdinalIgnoreCase);
        int validEntries = 0;
        int invalidEntries = 0;
        try
        {
            foreach (string sourceLine in File.ReadLines(catalogPath))
            {
                string line = sourceLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                int separatorIndex = line.IndexOf('=');
                if (separatorIndex <= 0 || separatorIndex == line.Length - 1)
                {
                    invalidEntries++;
                    continue;
                }

                string type = line.Substring(0, separatorIndex).Trim();
                string value = line.Substring(separatorIndex + 1).Trim();
                bool added;
                switch (type.ToLowerInvariant())
                {
                    case "guid":
                        added = guids.Add(value);
                        break;
                    case "name":
                        added = names.Add(value);
                        break;
                    case "file":
                        added = files.Add(NormalizeCatalogPath(value));
                        break;
                    case "sha256":
                        if (!TryNormalizeSha256(value, out string hash))
                        {
                            invalidEntries++;
                            continue;
                        }
                        added = hashes.Add(hash);
                        break;
                    case "menu-guid":
                        added = menuGuids.Add(value);
                        break;
                    case "menu-name":
                        added = menuNames.Add(value);
                        break;
                    case "menu-file":
                        added = menuFiles.Add(NormalizeCatalogPath(value));
                        break;
                    case "menu-sha256":
                        if (!TryNormalizeSha256(value, out string menuHash))
                        {
                            invalidEntries++;
                            continue;
                        }
                        added = menuHashes.Add(menuHash);
                        break;
                    default:
                        invalidEntries++;
                        continue;
                }

                if (added)
                {
                    validEntries++;
                }
            }
        }
        catch (UnauthorizedAccessException exception)
        {
            _signatureCatalogLastWriteTicks = lastWriteTicks;
            _signatureCatalogStatus = Text(
                "Could not read the signature catalog; access was denied.",
                "No se pudo leer el catálogo de firmas: acceso denegado.");
            Logger.LogWarning($"Could not read local signature catalog: {exception.Message}");
            return;
        }
        catch (IOException exception)
        {
            _signatureCatalogLastWriteTicks = lastWriteTicks;
            _signatureCatalogStatus = Text(
                "Could not read the signature catalog; see the BepInEx log.",
                "No se pudo leer el catálogo de firmas; consulta el registro de BepInEx.");
            Logger.LogWarning($"Could not read local signature catalog: {exception.Message}");
            return;
        }

        _catalogGuids.Clear();
        _catalogGuids.UnionWith(guids);
        _catalogNames.Clear();
        _catalogNames.UnionWith(names);
        _catalogFiles.Clear();
        _catalogFiles.UnionWith(files);
        _catalogHashes.Clear();
        _catalogHashes.UnionWith(hashes);
        _catalogMenuGuids.Clear();
        _catalogMenuGuids.UnionWith(menuGuids);
        _catalogMenuNames.Clear();
        _catalogMenuNames.UnionWith(menuNames);
        _catalogMenuFiles.Clear();
        _catalogMenuFiles.UnionWith(menuFiles);
        _catalogMenuHashes.Clear();
        _catalogMenuHashes.UnionWith(menuHashes);

        _catalogNames.UnionWith(BuiltInModNames);
        _catalogFiles.UnionWith(BuiltInModFiles);
        _catalogMenuNames.UnionWith(BuiltInMenuNames);
        _catalogMenuFiles.UnionWith(BuiltInMenuFiles);
        _builtInCatalogEntryCount =
            BuiltInModNames.Length
            + BuiltInModFiles.Length
            + BuiltInMenuNames.Length
            + BuiltInMenuFiles.Length;
        _signatureCatalogEntryCount = validEntries;
        _signatureCatalogLastWriteTicks = lastWriteTicks;
        _signatureCatalogStatus = Text(
            $"Loaded {validEntries} local and {_builtInCatalogEntryCount} built-in catalog signature(s).",
            $"Se cargaron {validEntries} firmas locales y {_builtInCatalogEntryCount} firmas integradas.");

        if (invalidEntries > 0)
        {
            Logger.LogWarning(
                $"Skipped {invalidEntries} invalid signature catalog line(s) in {catalogPath}.");
            _signatureCatalogStatus += Text(
                $" Skipped {invalidEntries} invalid line(s).",
                $" Se omitieron {invalidEntries} líneas no válidas.");
        }
    }

    private void RefreshInventory(bool forceCatalogReload = false, bool showStatus = false)
    {
        _nextRefresh = Time.unscaledTime + RefreshIntervalSeconds;
        LoadSignatureCatalog(forceCatalogReload);
        RefreshLoadedPlugins();
        RebuildMatchStates();

        if ((_scanEnabled.Value || showStatus) && _fileScanTask == null)
        {
            StartFileScan();
        }

        if (showStatus)
        {
            _actionStatus = Text(
                "Inventory refresh started; file scanning runs in the background.",
                "Actualización iniciada; el análisis de archivos se ejecuta en segundo plano.");
            _showScanCompletionStatus = true;
        }
    }

    private void StartFileScan()
    {
        string pluginRoot = Paths.PluginPath;
        _fileScanTask = Task.Run(() => ScanInstalledFiles(pluginRoot));
    }

    private void CompleteFileScan()
    {
        if (_fileScanTask == null || !_fileScanTask.IsCompleted)
        {
            return;
        }

        Task<FileScanResult> completedTask = _fileScanTask;
        _fileScanTask = null;
        if (completedTask.IsFaulted)
        {
            Logger.LogError($"Local DLL inventory scan failed: {completedTask.Exception?.Flatten()}");
            if (_showScanCompletionStatus)
            {
                _actionStatus = Text(
                    "Inventory scan failed; see the BepInEx log.",
                    "Falló el análisis del inventario; consulta el registro de BepInEx.");
            }
        }
        else if (completedTask.IsCanceled)
        {
            if (_showScanCompletionStatus)
            {
                _actionStatus = Text(
                    "Inventory scan was cancelled.",
                    "Se canceló el análisis del inventario.");
            }
        }
        else
        {
            FileScanResult result = completedTask.Result;
            _installedFiles.Clear();
            _installedFiles.AddRange(result.Files);
            foreach (string warning in result.Warnings)
            {
                Logger.LogWarning(warning);
            }

            RebuildMatchStates();
            if (_showScanCompletionStatus)
            {
                _actionStatus = Text(
                    $"Inventory refreshed: {_loadedPlugins.Count} loaded plugins, {_installedFiles.Count} DLL files.",
                    $"Inventario actualizado: {_loadedPlugins.Count} plugins cargados, {_installedFiles.Count} archivos DLL.");
            }
        }

        _showScanCompletionStatus = false;
    }

    private void SaveSettings()
    {
        _settingsDirty = false;
        try
        {
            Config.Save();
            _actionStatus = Text("Settings saved.", "Ajustes guardados.");
        }
        catch (UnauthorizedAccessException exception)
        {
            _actionStatus = Text("Could not save settings: access denied.", "No se pudieron guardar los ajustes: acceso denegado.");
            Logger.LogWarning($"Could not save checker settings: {exception.Message}");
        }
        catch (IOException exception)
        {
            _actionStatus = Text("Could not save settings; see the BepInEx log.", "No se pudieron guardar los ajustes; consulta el registro de BepInEx.");
            Logger.LogWarning($"Could not save checker settings: {exception.Message}");
        }
    }

    private void MarkSettingsDirty()
    {
        _settingsDirty = true;
        _settingsSaveTime = Time.unscaledTime + 0.75f;
    }

    private void RefreshLoadedPlugins()
    {
        _loadedPlugins.Clear();

        foreach (var pluginInfo in Chainloader.PluginInfos.Values)
        {
            string guid = pluginInfo.Metadata.GUID;
            if (string.Equals(guid, PluginGuid, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            _loadedPlugins.Add(new PluginRecord(
                pluginInfo.Metadata.Name,
                guid,
                pluginInfo.Metadata.Version.ToString()));
        }

        _loadedPlugins.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
    }

    private FileScanResult ScanInstalledFiles(string pluginRoot)
    {
        FileScanResult result = new();
        if (!Directory.Exists(pluginRoot))
        {
            result.Warnings.Add($"BepInEx plugin directory was not found: {pluginRoot}");
            return result;
        }

        string rootPrefix = pluginRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        try
        {
            foreach (string filePath in Directory.EnumerateFiles(pluginRoot, "*.dll", SearchOption.AllDirectories))
            {
                string relativePath = filePath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)
                    ? filePath.Substring(rootPrefix.Length)
                    : Path.GetFileName(filePath);
                relativePath = relativePath.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
                string sha256 = string.Empty;
                try
                {
                    sha256 = GetFileSha256(filePath);
                }
                catch (UnauthorizedAccessException exception)
                {
                    result.Warnings.Add($"Could not hash {relativePath}: {exception.Message}");
                }
                catch (IOException exception)
                {
                    result.Warnings.Add($"Could not hash {relativePath}: {exception.Message}");
                }

                result.Files.Add(new InstalledFileRecord(relativePath, sha256));
            }

            result.Files.Sort((left, right) =>
                StringComparer.OrdinalIgnoreCase.Compare(left.RelativePath, right.RelativePath));
        }
        catch (UnauthorizedAccessException exception)
        {
            result.Warnings.Add($"Could not read all DLL files under {pluginRoot}: {exception.Message}");
        }
        catch (IOException exception)
        {
            result.Warnings.Add($"Could not read all DLL files under {pluginRoot}: {exception.Message}");
        }

        return result;
    }

    private void RebuildMatchStates()
    {
        foreach (PluginRecord plugin in _loadedPlugins)
        {
            plugin.GuidMatch = _knownGuids.Contains(plugin.Guid) || _catalogGuids.Contains(plugin.Guid);
            plugin.NameMatch = _knownNames.Contains(plugin.Name) || _catalogNames.Contains(plugin.Name);
            plugin.MenuGuidMatch = _knownMenuGuidsParsed.Contains(plugin.Guid)
                || _catalogMenuGuids.Contains(plugin.Guid);
            plugin.MenuNameMatch = _knownMenuNamesParsed.Contains(plugin.Name)
                || _catalogMenuNames.Contains(plugin.Name);
        }

        foreach (InstalledFileRecord file in _installedFiles)
        {
            file.PathMatch = _knownFiles.Contains(file.RelativePath)
                || _knownFiles.Contains(Path.GetFileName(file.RelativePath))
                || _catalogFiles.Contains(file.RelativePath)
                || _catalogFiles.Contains(Path.GetFileName(file.RelativePath));
            file.HashMatch = !string.IsNullOrEmpty(file.Sha256)
                && (_knownHashes.Contains(file.Sha256) || _catalogHashes.Contains(file.Sha256));
            file.MenuPathMatch = _knownMenuFilesParsed.Contains(file.RelativePath)
                || _knownMenuFilesParsed.Contains(Path.GetFileName(file.RelativePath))
                || _catalogMenuFiles.Contains(file.RelativePath)
                || _catalogMenuFiles.Contains(Path.GetFileName(file.RelativePath));
            file.MenuHashMatch = !string.IsNullOrEmpty(file.Sha256)
                && (_knownMenuHashesParsed.Contains(file.Sha256)
                    || _catalogMenuHashes.Contains(file.Sha256));
        }
    }

    private static bool TryNormalizeSha256(string value, out string normalized)
    {
        normalized = value.Trim().Replace(" ", string.Empty).ToUpperInvariant();
        return normalized.Length == 64 && normalized.All(Uri.IsHexDigit);
    }

    private static string NormalizeCatalogPath(string path)
    {
        return path.Trim()
            .Replace('\\', Path.DirectorySeparatorChar)
            .Replace('/', Path.DirectorySeparatorChar);
    }

    private string GetFileSha256(string filePath)
    {
        FileInfo fileInfo = new(filePath);
        long lastWriteTicks = fileInfo.LastWriteTimeUtc.Ticks;
        if (_fileHashCache.TryGetValue(filePath, out FileHashCacheEntry cached)
            && cached.Length == fileInfo.Length
            && cached.LastWriteTicks == lastWriteTicks)
        {
            return cached.Sha256;
        }

        string sha256;
        using (FileStream stream = File.OpenRead(filePath))
        using (SHA256 algorithm = SHA256.Create())
        {
            sha256 = BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", string.Empty);
        }

        _fileHashCache[filePath] = new FileHashCacheEntry(fileInfo.Length, lastWriteTicks, sha256);
        return sha256;
    }

    private void ExportInventoryReport()
    {
        string reportPath = Path.Combine(Paths.ConfigPath, "GorillaTagChecker-inventory.txt");
        try
        {
            Directory.CreateDirectory(Paths.ConfigPath);
            StringBuilder report = new();
            report.AppendLine("Gorilla Tag Checker - local inventory");
            report.AppendLine($"Created UTC: {DateTime.UtcNow:O}");
            report.AppendLine();
            report.AppendLine($"Loaded BepInEx plugins: {_loadedPlugins.Count}");
            foreach (PluginRecord plugin in _loadedPlugins)
            {
                report.AppendLine($"Plugin: {plugin.Name} | GUID: {plugin.Guid} | Version: {plugin.Version}");
            }

            report.AppendLine();
            report.AppendLine($"DLL files under BepInEx/plugins: {_installedFiles.Count}");
            foreach (InstalledFileRecord file in _installedFiles)
            {
                report.AppendLine($"DLL: {file.RelativePath} | SHA-256: {file.Sha256}");
            }

            File.WriteAllText(reportPath, report.ToString(), Encoding.UTF8);
            _reportStatus = Text($"Report exported: {reportPath}", $"Informe exportado: {reportPath}");
            Logger.LogInfo($"Local plugin inventory exported to {reportPath}");
        }
        catch (UnauthorizedAccessException exception)
        {
            _reportStatus = Text("Could not write the report; access was denied.", "No se pudo escribir el informe: acceso denegado.");
            Logger.LogWarning($"Could not export local inventory report: {exception.Message}");
        }
        catch (IOException exception)
        {
            _reportStatus = Text("Could not write the report; see the BepInEx log.", "No se pudo escribir el informe; consulta el registro de BepInEx.");
            Logger.LogWarning($"Could not export local inventory report: {exception.Message}");
        }
    }

    private sealed class FileScanResult
    {
        public List<InstalledFileRecord> Files { get; } = new();
        public List<string> Warnings { get; } = new();
    }

    private sealed class PluginRecord
    {
        public PluginRecord(string name, string guid, string version)
        {
            Name = name;
            Guid = guid;
            Version = version;
        }

        public string Name { get; }
        public string Guid { get; }
        public string Version { get; }
        public bool GuidMatch { get; set; }
        public bool NameMatch { get; set; }
        public bool MenuGuidMatch { get; set; }
        public bool MenuNameMatch { get; set; }
        public bool MenuMatch => MenuGuidMatch || MenuNameMatch;
        public bool IsMatch => GuidMatch || NameMatch || MenuMatch;
    }

    private sealed class InstalledFileRecord
    {
        public InstalledFileRecord(string relativePath, string sha256)
        {
            RelativePath = relativePath;
            Sha256 = sha256;
        }

        public string RelativePath { get; }
        public string Sha256 { get; }
        public bool PathMatch { get; set; }
        public bool HashMatch { get; set; }
        public bool MenuPathMatch { get; set; }
        public bool MenuHashMatch { get; set; }
        public bool MenuMatch => MenuPathMatch || MenuHashMatch;
        public bool IsMatch => PathMatch || HashMatch || MenuMatch;
    }

    private sealed class FileHashCacheEntry
    {
        public FileHashCacheEntry(long length, long lastWriteTicks, string sha256)
        {
            Length = length;
            LastWriteTicks = lastWriteTicks;
            Sha256 = sha256;
        }

        public long Length { get; }
        public long LastWriteTicks { get; }
        public string Sha256 { get; }
    }
}
