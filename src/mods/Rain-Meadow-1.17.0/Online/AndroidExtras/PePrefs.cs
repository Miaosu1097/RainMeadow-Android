using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RainMeadow;

/// <summary>PE 小型界面偏好（不进模组配置 UI，只存本地小文件，重启保留）。</summary>
internal static class PePrefs
{
    private static bool loaded;
    private static readonly Dictionary<string, string> values = new Dictionary<string, string>();

    internal static bool PublicLobbiesOnly
    {
        get => GetString("public_lobbies_only", "0") == "1";
        set => SetString("public_lobbies_only", value ? "1" : "0");
    }

    /// <summary>是否持久保存大厅筛选配置（默认开）。关闭时重置筛选为默认且不再写入。</summary>
    internal static bool PersistLobbyFilters
    {
        get => GetString("persist_lobby_filters", "1") == "1";
        set => SetString("persist_lobby_filters", value ? "1" : "0");
    }

    internal static void ResetLobbyFilters()
    {
        SetString("public_lobbies_only", "0");
        SetString("lobby_filter_gamemode", "__any");
        SetString("lobby_filter_mods", "Any");
    }

    /// <summary>大厅筛选：游戏模式（"__any" 或 OnlineGameModeType 名）。</summary>
    internal static string LobbyFilterGamemode
    {
        get => GetString("lobby_filter_gamemode", "__any");
        set => SetString("lobby_filter_gamemode", string.IsNullOrEmpty(value) ? "__any" : value);
    }

    /// <summary>大厅筛选：房间模组（ListItem name，如 Any / MSC / Exact ...）。</summary>
    internal static string LobbyFilterMods
    {
        get => GetString("lobby_filter_mods", "Any");
        set => SetString("lobby_filter_mods", string.IsNullOrEmpty(value) ? "Any" : value);
    }

    internal static string GetString(string key, string defaultValue)
    {
        Load();
        return values.TryGetValue(key, out string value) ? value : defaultValue;
    }

    internal static void SetString(string key, string value)
    {
        Load();
        value ??= "";
        if (values.TryGetValue(key, out string current) && current == value) return;
        values[key] = value;
        Save();
    }

    private static string FilePath => Path.Combine(Application.persistentDataPath, "pe_prefs.txt");

    private static void Load()
    {
        if (loaded) return;
        loaded = true;
        try
        {
            if (!File.Exists(FilePath)) return;
            foreach (var raw in File.ReadAllLines(FilePath))
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                values[raw.Substring(0, eq).Trim()] = raw.Substring(eq + 1).Trim();
            }
        }
        catch { }
    }

    private static void Save()
    {
        try
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in values) sb.Append(kv.Key).Append('=').Append(kv.Value).Append((char)10);
            File.WriteAllText(FilePath, sb.ToString());
        }
        catch { }
    }
}
