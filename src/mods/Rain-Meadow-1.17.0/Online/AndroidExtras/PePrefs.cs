using System;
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

    /// <summary>大厅筛选：好友创建的房间置顶（默认关）。</summary>
    internal static bool FriendsLobbiesOnTop
    {
        get => GetString("friends_lobbies_on_top", "0") == "1";
        set => SetString("friends_lobbies_on_top", value ? "1" : "0");
    }
    /// <summary>筛选页：是否显示好友标记（默认开）。</summary>
    internal static bool ShowFriendMarkers
    {
        get => GetString("show_friend_markers", "1") == "1";
        set => SetString("show_friend_markers", value ? "1" : "0");
    }
    /// <summary>创建房间配置持久化（默认关）。</summary>
    internal static bool PersistLobbyCreateConfig
    {
        get => GetString("persist_lobby_create_config", "0") == "1";
        set => SetString("persist_lobby_create_config", value ? "1" : "0");
    }
    internal static string CreateLobbyMode
    {
        get => GetString("create_lobby_mode", "Meadow");
        set => SetString("create_lobby_mode", string.IsNullOrEmpty(value) ? "Meadow" : value);
    }
    internal static string CreateLobbyVisibility
    {
        get => GetString("create_lobby_visibility", "Public");
        set => SetString("create_lobby_visibility", string.IsNullOrEmpty(value) ? "Public" : value);
    }
    internal static string CreateLobbyPassword
    {
        get => GetString("create_lobby_password", "");
        set => SetString("create_lobby_password", value ?? "");
    }
    internal static int CreateLobbyMaxPlayers
    {
        get { int.TryParse(GetString("create_lobby_max_players", "4"), out int v); return Math.Max(2, Math.Min(32, v)); }
        set => SetString("create_lobby_max_players", Math.Max(2, Math.Min(32, value)).ToString());
    }
    internal static bool CreateLobbyCheats
    {
        get => GetString("create_lobby_cheats", "0") == "1";
        set => SetString("create_lobby_cheats", value ? "1" : "0");
    }
    /// <summary>大厅筛选：仅私密房间（默认关）。</summary>
    internal static bool PrivateLobbiesOnly
    {
        get => GetString("private_lobbies_only", "0") == "1";
        set => SetString("private_lobbies_only", value ? "1" : "0");
    }
    /// <summary>大厅筛选：最大房间容量（0~99，默认99）。</summary>
    internal static int LobbyFilterMaxPlayers
    {
        get { int.TryParse(GetString("lobby_filter_max_players", "99"), out int v); return Math.Max(0, Math.Min(99, v)); }
        set => SetString("lobby_filter_max_players", Math.Max(0, Math.Min(99, value)).ToString());
    }
    internal static void ResetLobbyFilters()
    {
        SetString("public_lobbies_only", "0");
        SetString("private_lobbies_only", "0");
        SetString("show_friend_markers", "1");
        SetString("lobby_filter_max_players", "99");
        SetString("friends_lobbies_on_top", "0");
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
