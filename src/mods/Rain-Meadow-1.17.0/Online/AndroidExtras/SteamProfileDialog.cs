#if MEADOW_STEAM_PROBE
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Menu;
using RWCustom;
using SteamKit2;
using UnityEngine;
using UnityEngine.Networking;

namespace RainMeadow
{
    [Serializable]
    internal sealed class SteamProfileData
    {
        public long Id;
        public string Name = "";
        public string RealName = "";
        public string Location = "";
        public string Summary = "";
        public string AvatarUrl = "";
        public string MemberSince = "";
        public string PrivacyState = "";
        public int Level = -1;
        public long CreatedUnix;
        public long UpdatedMs;
        public long LevelAttemptMs;
        public int ProfileState; // 0 未知, 1 成功, 2 失败/未公开
    }

    [Serializable]
    internal sealed class FriendRequestEntry
    {
        public long SteamId;
        public string Name = "";
        public long TimeMs;
        public int Status; // 0 待处理, 1 已同意, 2 已拒绝
    }

    [Serializable]
    internal sealed class FriendRequestFile
    {
        public List<FriendRequestEntry> items = new List<FriendRequestEntry>();
    }

    /// <summary>Steam 玩家资料本地仓库：资料 json + 头像 png 全部落盘持久化（跨重启保留）。</summary>
    internal static class SteamProfileStore
    {
        private static readonly object Lock = new object();
        private static readonly Dictionary<ulong, SteamProfileData> Mem = new Dictionary<ulong, SteamProfileData>();
        private static readonly Dictionary<ulong, long> Ver = new Dictionary<ulong, long>();
        private static readonly Dictionary<ulong, long> LastRequestMs = new Dictionary<ulong, long>();
        private static readonly HashSet<ulong> HttpBusy = new HashSet<ulong>();
        private static readonly HashSet<ulong> InfoBusy = new HashSet<ulong>();
        private static readonly Dictionary<ulong, EResult> AddResults = new Dictionary<ulong, EResult>();
        private static readonly HashSet<ulong> DownloadingIds = new HashSet<ulong>();
        private static readonly Dictionary<ulong, long> LastAvatarFailMs = new Dictionary<ulong, long>();

        internal static string Dir => Path.Combine(Application.persistentDataPath, "friend_profiles");
        internal static string AvatarDir => Path.Combine(Application.persistentDataPath, "friend_avatars");
        internal static string AvatarPath(ulong id) => Path.Combine(AvatarDir, id + ".png");
        private static string DataPath(ulong id) => Path.Combine(Dir, id + ".json");

        private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        private static SteamProfileData Clone(SteamProfileData d) => new SteamProfileData
        {
            Id = d.Id,
            Name = d.Name,
            RealName = d.RealName,
            Location = d.Location,
            Summary = d.Summary,
            AvatarUrl = d.AvatarUrl,
            MemberSince = d.MemberSince,
            PrivacyState = d.PrivacyState,
            Level = d.Level,
            CreatedUnix = d.CreatedUnix,
            UpdatedMs = d.UpdatedMs,
            LevelAttemptMs = d.LevelAttemptMs,
            ProfileState = d.ProfileState
        };

        private static SteamProfileData GetLocked(ulong id)
        {
            if (Mem.TryGetValue(id, out var d)) return d;
            try
            {
                if (File.Exists(DataPath(id)))
                {
                    var loaded = JsonUtility.FromJson<SteamProfileData>(File.ReadAllText(DataPath(id)));
                    if (loaded != null)
                    {
                        loaded.Id = (long)id;
                        Mem[id] = loaded;
                        return loaded;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[profile] load fail id=" + id + " " + e.GetType().Name);
            }
            d = new SteamProfileData { Id = (long)id };
            Mem[id] = d;
            return d;
        }

        private static void SaveLocked(SteamProfileData d)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(DataPath((ulong)d.Id), JsonUtility.ToJson(d));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[profile] save fail id=" + d.Id + " " + e.GetType().Name);
            }
        }

        private static void Bump(ulong id)
        {
            Ver.TryGetValue(id, out long v);
            Ver[id] = v + 1;
        }

        internal static SteamProfileData Get(ulong id)
        {
            lock (Lock) return Clone(GetLocked(id));
        }

        internal static long GetVersion(ulong id)
        {
            lock (Lock) { Ver.TryGetValue(id, out long v); return v; }
        }

        internal static string PeekName(ulong id)
        {
            lock (Lock) return GetLocked(id).Name ?? "";
        }

        internal static void CacheName(ulong id, string name)
        {
            if (id == 0 || string.IsNullOrEmpty(name)) return;
            bool changed = false;
            lock (Lock)
            {
                var d = GetLocked(id);
                if (d.Name != name)
                {
                    d.Name = name;
                    d.UpdatedMs = Now;
                    SaveLocked(d);
                    Bump(id);
                    changed = true;
                }
            }
            if (changed) { }
        }

        private static bool AvatarEnabled()
        {
            try
            {
                var o = RainMeadow.rainMeadowOptions;
                return o == null || o.DownloadPlayerAvatars.Value;
            }
            catch { return true; }
        }

        internal static void OnPersona(ulong id, string name, byte[]? avatarHash, bool allowDownload = false)
        {
            try
            {
                string hashUrl = "";
                if (avatarHash != null && avatarHash.Length > 0)
                {
                    var sb = new StringBuilder(avatarHash.Length * 2);
                    for (int i = 0; i < avatarHash.Length; i++) sb.Append(avatarHash[i].ToString("x2"));
                    hashUrl = "https://avatars.steamstatic.com/" + sb + "_full.jpg";
                }
                string targetUrl = "";
                lock (Lock)
                {
                    var d = GetLocked(id);
                    bool changed = false;
                    if (!string.IsNullOrEmpty(name) && d.Name != name) { d.Name = name; changed = true; }
                    if (hashUrl != "" && d.AvatarUrl != hashUrl) { d.AvatarUrl = hashUrl; changed = true; }
                    if (changed)
                    {
                        d.UpdatedMs = Now;
                        SaveLocked(d);
                        Bump(id);
                    }
                    if (allowDownload && !string.IsNullOrEmpty(d.AvatarUrl) && (changed || !File.Exists(AvatarPath(id))))
                        targetUrl = d.AvatarUrl;
                }
                if (allowDownload && targetUrl != "" && AvatarEnabled()) JavaSteamPump.RunCoroutine(CoDownloadAvatar(id, targetUrl));
            }
            catch { }
        }

        internal static void OnFriendAdded(ulong id, EResult result)
        {
            lock (Lock) AddResults[id] = result;
        }

        internal static bool HasAddResult(ulong id, out EResult result)
        {
            lock (Lock) return AddResults.TryGetValue(id, out result);
        }

        internal static bool IsAvatarDownloading(ulong id)
        {
            lock (Lock) return DownloadingIds.Contains(id);
        }

        internal static bool IsAvatarQueued(ulong id)
        {
            lock (Lock)
            {
                if (DownloadingIds.Contains(id)) return true;
                var d = GetLocked(id);
                if (string.IsNullOrEmpty(d.AvatarUrl)) return false;
                if (File.Exists(AvatarPath(id))) return false;
                long now = Now;
                if (LastAvatarFailMs.TryGetValue(id, out long t) && now - t <= 60000) return false;
                return true;
            }
        }

        internal static bool AvatarRecentlyFailed(ulong id)
        {
            lock (Lock)
            {
                long now = Now;
                return LastAvatarFailMs.TryGetValue(id, out long t) && now - t <= 60000;
            }
        }

        private static void ApplyProfileInfo(ulong id, SteamFriends.ProfileInfoCallback cb)
        {
            if (cb == null) return;
            if (cb.Result != EResult.OK)
            {
                Debug.Log("[profile] info fail id=" + id + " result=" + cb.Result);
                lock (Lock)
                {
                    var d = GetLocked(id);
                    if (d.ProfileState == 0) d.ProfileState = 2;
                    d.UpdatedMs = Now;
                    SaveLocked(d);
                    Bump(id);
                }
                return;
            }
            string loc = string.Join(", ", new[] { cb.CityName, cb.StateName, cb.CountryName }.Where(s => !string.IsNullOrEmpty(s)));
            long created = 0;
            try
            {
                var t = cb.TimeCreated;
                if (t.Year > 1970)
                {
                    if (t.Kind == DateTimeKind.Unspecified) t = DateTime.SpecifyKind(t, DateTimeKind.Utc);
                    created = new DateTimeOffset(t.ToUniversalTime()).ToUnixTimeSeconds();
                }
            }
            catch { }
            lock (Lock)
            {
                var d = GetLocked(id);
                if (!string.IsNullOrEmpty(cb.RealName)) d.RealName = cb.RealName;
                if (!string.IsNullOrEmpty(loc)) d.Location = loc;
                if (!string.IsNullOrEmpty(cb.Summary)) d.Summary = cb.Summary.Replace("\r", " ").Replace("\n", " ");
                if (created > 0) d.CreatedUnix = created;
                d.ProfileState = 1;
                d.UpdatedMs = Now;
                SaveLocked(d);
                Bump(id);
            }
            Debug.Log("[profile] info id=" + id + " created=" + created + " loc=" + loc + " summary=" + (cb.Summary ?? "").Length);
        }

        private static async Task FetchInfoAsync(SteamLobbySession s, ulong id)
        {
            try
            {
                var task = s.RequestProfileInfoAsync(id);
                var first = await Task.WhenAny(task, Task.Delay(8000)).ConfigureAwait(false);
                if (first != task)
                {
                    Debug.Log("[profile] info timeout id=" + id);
                    return;
                }
                var cb = await task.ConfigureAwait(false);
                ApplyProfileInfo(id, cb);
            }
            catch (Exception e)
            {
                Debug.Log("[profile] info err id=" + id + " " + e.GetType().Name);
                lock (Lock)
                {
                    var d = GetLocked(id);
                    if (d.ProfileState == 0) d.ProfileState = 2;
                    SaveLocked(d);
                    Bump(id);
                }
            }
            finally
            {
                lock (Lock) InfoBusy.Remove(id);
            }
        }

        internal static void Request(SteamLobbySession? s, ulong id, bool allowAvatar = true)
        {
            if (id == 0) return;
            try
            {
                long now = Now;
                bool startHttp = false;
                string retryAvatar = "";
                lock (Lock)
                {
                    if (!LastRequestMs.TryGetValue(id, out long last) || now - last > 60000)
                    {
                        LastRequestMs[id] = now;
                        if (HttpBusy.Add(id))
                        {
                            startHttp = true;
                            var d0 = GetLocked(id);
                            d0.LevelAttemptMs = now;
                            d0.UpdatedMs = now;
                            SaveLocked(d0);
                        }
                        var da = GetLocked(id);
                        if (!string.IsNullOrEmpty(da.AvatarUrl) && !File.Exists(AvatarPath(id))) retryAvatar = da.AvatarUrl;
                    }
                }
                if (startHttp) JavaSteamPump.RunCoroutine(CoFetchHttp(id, allowAvatar));
                if (allowAvatar && retryAvatar != "" && AvatarEnabled()) JavaSteamPump.RunCoroutine(CoDownloadAvatar(id, retryAvatar));

                if (s != null)
                {
                    bool startInfo;
                    lock (Lock) startInfo = InfoBusy.Add(id);
                    if (startInfo)
                    {
                        try { s.RequestFriendInfo(id); } catch { }
                        try
                        {
                            var hash = s.AvatarHashOf(id);
                            if (hash != null && hash.Length > 0) OnPersona(id, "", hash, allowAvatar);
                        }
                        catch { }
                        _ = FetchInfoAsync(s, id);
                    }
                }
            }
            catch (Exception e) { Debug.Log("[profile] request fail id=" + id + " " + e.GetType().Name); }
        }

        private static string XmlField(string xml, string tag)
        {
            try
            {
                var m = Regex.Match(xml, "<" + tag + ">(.*?)</" + tag + ">", RegexOptions.Singleline);
                if (!m.Success) return "";
                string s = m.Groups[1].Value;
                s = s.Replace("<![CDATA[", "").Replace("]]>", "");
                s = System.Net.WebUtility.HtmlDecode(s);
                return s.Trim();
            }
            catch { return ""; }
        }

        private static void ApplyXml(ulong id, string xml, bool allowAvatar = true)
        {
            string privacy = XmlField(xml, "privacyState");
            string name = XmlField(xml, "steamID");
            string avatar = XmlField(xml, "avatarFull");
            string location = XmlField(xml, "location");
            string memberSince = XmlField(xml, "memberSince");
            string summary = XmlField(xml, "summary");
            string realName = XmlField(xml, "realname");

            bool privateProfile = string.Equals(privacy, "private", StringComparison.OrdinalIgnoreCase);
            lock (Lock)
            {
                var d = GetLocked(id);
                if (!string.IsNullOrEmpty(name) && string.IsNullOrEmpty(d.Name)) d.Name = name;
                if (!string.IsNullOrEmpty(avatar)) d.AvatarUrl = avatar;
                if (!string.IsNullOrEmpty(location)) d.Location = location;
                if (!string.IsNullOrEmpty(memberSince)) d.MemberSince = memberSince;
                if (!string.IsNullOrEmpty(realName)) d.RealName = realName;
                if (!string.IsNullOrEmpty(summary)) d.Summary = summary.Replace("\r", " ").Replace("\n", " ");
                d.PrivacyState = privacy;
                d.ProfileState = privateProfile ? 2 : (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(avatar) ? d.ProfileState : 1);
                d.UpdatedMs = Now;
                SaveLocked(d);
                Bump(id);
            }
            if (allowAvatar && !string.IsNullOrEmpty(avatar)) EnsureAvatar(id, avatar);
        }

        private static void EnsureAvatar(ulong id, string url)
        {
            if (string.IsNullOrEmpty(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
            bool need = false;
            lock (Lock)
            {
                var d = GetLocked(id);
                bool changed = d.AvatarUrl != url;
                d.AvatarUrl = url;
                if (changed)
                {
                    d.UpdatedMs = Now;
                    SaveLocked(d);
                    Bump(id);
                }
                need = changed || !File.Exists(AvatarPath(id));
            }
            if (need && AvatarEnabled()) JavaSteamPump.RunCoroutine(CoDownloadAvatar(id, url));
        }

        private static int ParseLevel(string html)
        {
            if (string.IsNullOrEmpty(html)) return -1;
            string[] patterns =
            {
                "friendPlayerLevelNum[^>]*>\\s*(\\d+)",
                "profile_xp_block_level[^>]*>\\s*(\\d+)",
                "\"profile_xp_block_level\"[^>]*>\\s*(\\d+)"
            };
            foreach (var pat in patterns)
            {
                try
                {
                    var m = Regex.Match(html, pat);
                    if (m.Success && int.TryParse(m.Groups[1].Value, out int v) && v >= 0 && v < 100000) return v;
                }
                catch { }
            }
            return -1;
        }

        private static void ConfigureRequest(UnityWebRequest req, int timeout)
        {
            try
            {
                req.timeout = timeout;
                req.SetRequestHeader("User-Agent", "Mozilla/5.0 (Linux; Android 10)");
            }
            catch { }
        }

        private static IEnumerator CoFetchHttp(ulong id, bool allowAvatar = true)
        {
            string xml = "";
            string xmlUrl = "https://steamcommunity.com/profiles/" + id + "/?xml=1";
            using (var req = UnityWebRequest.Get(xmlUrl))
            {
                ConfigureRequest(req, 12);
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    xml = req.downloadHandler.text ?? "";
                }
                else
                {
                    Debug.Log("[profile] xml fail id=" + id + " code=" + req.responseCode);
                }
            }
            if (!string.IsNullOrEmpty(xml))
            {
                try { ApplyXml(id, xml, allowAvatar); }
                catch (Exception e) { Debug.Log("[profile] xml parse err " + e.GetType().Name); }
            }

            int lvl = -1;
            string htmlUrl = "https://steamcommunity.com/profiles/" + id + "/?l=english";
            using (var req = UnityWebRequest.Get(htmlUrl))
            {
                ConfigureRequest(req, 12);
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    lvl = ParseLevel(req.downloadHandler.text ?? "");
                else
                    Debug.Log("[profile] html fail id=" + id + " code=" + req.responseCode);
            }

            lock (Lock)
            {
                var d = GetLocked(id);
                if (lvl >= 0) d.Level = lvl;
                if (d.ProfileState == 0 && string.IsNullOrEmpty(xml)) d.ProfileState = 2;
                d.UpdatedMs = Now;
                SaveLocked(d);
                Bump(id);
                HttpBusy.Remove(id);
            }
            Debug.Log("[profile] http done id=" + id + " level=" + lvl + " xml=" + (xml.Length > 0));
        }

        private static IEnumerator CoDownloadAvatar(ulong id, string url)
        {
            bool start;
            lock (Lock) start = DownloadingIds.Add(id);
            if (!start) yield break;
            if (!AvatarEnabled())
            {
                lock (Lock) DownloadingIds.Remove(id);
                yield break;
            }
            var candidates = new List<string>();
            if (!string.IsNullOrEmpty(url)) candidates.Add(url);
            try
            {
                string fileName = url.Substring(url.LastIndexOf('/') + 1);
                int us = fileName.LastIndexOf("_full.", StringComparison.Ordinal);
                string baseName = us >= 0 ? fileName.Substring(0, us) : fileName;
                if (!string.IsNullOrEmpty(fileName) && fileName != url)
                {
                    string akamai = "https://avatars.akamai.steamstatic.com/" + fileName;
                    if (!candidates.Contains(akamai)) candidates.Add(akamai);
                    if (us >= 0)
                    {
                        string medium = "https://avatars.steamstatic.com/" + baseName + "_medium.jpg";
                        if (!candidates.Contains(medium)) candidates.Add(medium);
                        string mediumA = "https://avatars.akamai.steamstatic.com/" + baseName + "_medium.jpg";
                        if (!candidates.Contains(mediumA)) candidates.Add(mediumA);
                    }
                }
            }
            catch { }

            byte[]? bytes = null;
            for (int c = 0; c < candidates.Count && bytes == null; c++)
            {
                for (int attempt = 0; attempt < 2 && bytes == null; attempt++)
                {
                    using (var req = UnityWebRequest.Get(candidates[c]))
                    {
                        ConfigureRequest(req, 12);
                        yield return req.SendWebRequest();
                        if (req.result == UnityWebRequest.Result.Success && req.downloadHandler.data != null && req.downloadHandler.data.Length > 256)
                            bytes = req.downloadHandler.data;
                        else
                            Debug.Log("[profile] avatar try fail id=" + id + " code=" + req.responseCode + " url=" + candidates[c]);
                    }
                    if (bytes == null) yield return new WaitForSeconds(1f);
                }
            }
            try
            {
                if (bytes != null && bytes.Length > 256)
                {
                    Directory.CreateDirectory(AvatarDir);
                    string path = AvatarPath(id);
                    string tmp = path + ".tmp";
                    File.WriteAllBytes(tmp, bytes);
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                    lock (Lock)
                    {
                        var d = GetLocked(id);
                        d.UpdatedMs = Now;
                        SaveLocked(d);
                        Bump(id);
                    }
                    Debug.Log("[profile] avatar saved id=" + id + " bytes=" + bytes.Length);
                    lock (Lock) LastAvatarFailMs.Remove(id);
                }
                else
                {
                    Debug.Log("[profile] avatar all failed id=" + id + " candidates=" + candidates.Count);
                    lock (Lock) LastAvatarFailMs[id] = Now;
                }
            }
            catch (Exception e) { Debug.Log("[profile] avatar write fail id=" + id + " " + e.GetType().Name); lock (Lock) LastAvatarFailMs[id] = Now; }
            lock (Lock) DownloadingIds.Remove(id);
        }

    }

    /// <summary>收到的好友申请本地持久化表（未处理跨重启保留）。</summary>
    internal static class FriendRequestStore
    {
        private static readonly object Lock = new object();
        private static List<FriendRequestEntry> items = new List<FriendRequestEntry>();
        private static bool loaded;
        private static long ver;
        private static string FilePath => Path.Combine(Application.persistentDataPath, "friend_requests.json");

        private static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                if (!File.Exists(FilePath)) return;
                var file = JsonUtility.FromJson<FriendRequestFile>(File.ReadAllText(FilePath));
                if (file?.items != null) items = file.items.Where(e => e != null && e.SteamId != 0).ToList();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AndroidExtras] friend_requests load: " + e.GetType().Name);
            }
        }

        private static void SaveLocked()
        {
            try
            {
                File.WriteAllText(FilePath, JsonUtility.ToJson(new FriendRequestFile { items = items }));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AndroidExtras] friend_requests save: " + e.GetType().Name);
            }
        }

        private static FriendRequestEntry? FindLocked(ulong id)
        {
            long sid = (long)id;
            for (int i = 0; i < items.Count; i++)
                if (items[i].SteamId == sid) return items[i];
            return null;
        }

        private static FriendRequestEntry CloneEntry(FriendRequestEntry e) => new FriendRequestEntry
        {
            SteamId = e.SteamId,
            Name = e.Name,
            TimeMs = e.TimeMs,
            Status = e.Status
        };

        internal static long Version
        {
            get { lock (Lock) { EnsureLoaded(); return ver; } }
        }

        internal static List<FriendRequestEntry> Pending()
        {
            lock (Lock)
            {
                EnsureLoaded();
                return items.Where(e => e.Status == 0)
                    .OrderByDescending(e => e.TimeMs)
                    .Select(CloneEntry).ToList();
            }
        }

        internal static int PendingCount
        {
            get
            {
                lock (Lock)
                {
                    EnsureLoaded();
                    int n = 0;
                    for (int i = 0; i < items.Count; i++) if (items[i].Status == 0) n++;
                    return n;
                }
            }
        }

        internal static List<FriendRequestEntry> PendingNeedingName()
        {
            lock (Lock)
            {
                EnsureLoaded();
                return items.Where(e => e.Status == 0 && string.IsNullOrEmpty(e.Name)).Select(CloneEntry).ToList();
            }
        }

        internal static void OnPersona(ulong id, string name)
        {
            if (id == 0 || string.IsNullOrEmpty(name)) return;
            lock (Lock)
            {
                EnsureLoaded();
                var e = FindLocked(id);
                if (e != null && e.Status == 0 && e.Name != name)
                {
                    e.Name = name;
                    SaveLocked();
                    ver++;
                }
            }
        }

        internal static void SyncFromFriendsList(SteamFriends.FriendsListCallback cb)
        {
            bool changed = false;
            try
            {
                lock (Lock)
                {
                    EnsureLoaded();
                    long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    var incoming = new HashSet<ulong>();
                    foreach (var f in cb.FriendList)
                    {
                        if (f == null || f.SteamID == null) continue;
                        if (f.SteamID.AccountType != EAccountType.Individual) continue;
                        ulong id = f.SteamID.ConvertToUInt64();
                        var rel = f.Relationship;
                        if (rel == EFriendRelationship.RequestRecipient)
                        {
                            incoming.Add(id);
                            var e = FindLocked(id);
                            if (e == null)
                            {
                                e = new FriendRequestEntry { SteamId = (long)id, Name = SteamProfileStore.PeekName(id), TimeMs = now, Status = 0 };
                                items.Add(e);
                                changed = true;
                                Debug.Log("[AndroidExtras] friend request received: " + id);
                            }
                            else if (e.Status != 0 && cb.Incremental)
                            {
                                e.Status = 0;
                                e.TimeMs = now;
                                if (string.IsNullOrEmpty(e.Name)) e.Name = SteamProfileStore.PeekName(id);
                                changed = true;
                                Debug.Log("[AndroidExtras] friend request re-received: " + id);
                            }
                        }
                        else if (rel == EFriendRelationship.Friend)
                        {
                            var e = FindLocked(id);
                            if (e != null && e.Status == 0)
                            {
                                e.Status = 1;
                                changed = true;
                                Debug.Log("[AndroidExtras] friend request already accepted: " + id);
                            }
                        }
                        else if (rel == EFriendRelationship.None || rel == EFriendRelationship.Blocked
                                 || rel == EFriendRelationship.Ignored || rel == EFriendRelationship.IgnoredFriend)
                        {
                            var e = FindLocked(id);
                            if (e != null && e.Status == 0)
                            {
                                e.Status = 2;
                                changed = true;
                                Debug.Log("[AndroidExtras] friend request gone: " + id);
                            }
                        }
                    }
                    if (!cb.Incremental)
                    {
                        for (int i = 0; i < items.Count; i++)
                        {
                            var e = items[i];
                            if (e.Status != 0) continue;
                            if (!incoming.Contains((ulong)e.SteamId))
                            {
                                e.Status = 2;
                                changed = true;
                            }
                        }
                    }
                    if (changed)
                    {
                        SaveLocked();
                        ver++;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AndroidExtras] friend_requests sync: " + e.GetType().Name);
            }
            if (changed) Debug.Log("[AndroidExtras] friend requests updated, pending=" + PendingCount);
        }

        internal static void Mark(ulong id, int status)
        {
            if (id == 0) return;
            lock (Lock)
            {
                EnsureLoaded();
                var e = FindLocked(id);
                if (e != null && e.Status != status)
                {
                    e.Status = status;
                    SaveLocked();
                    ver++;
                }
            }
        }
    }

    [Serializable]
    internal sealed class MetPlayerEntry
    {
        public long SteamId;
        public string Name = "";
        public int Count;
        public long FirstMs;
        public long LastMs;
    }

    [Serializable]
    internal sealed class MetPlayerFile
    {
        public List<MetPlayerEntry> items = new List<MetPlayerEntry>();
    }

    /// <summary>遇见过的玩家累计表（本地持久化 met_players.json）。</summary>
    internal static class MetPlayerStore
    {
        private static readonly object Lock = new object();
        private static List<MetPlayerEntry> items = new List<MetPlayerEntry>();
        private static bool loaded;
        private static string FilePath => Path.Combine(Application.persistentDataPath, "met_players.json");

        private static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                if (!File.Exists(FilePath)) return;
                var file = JsonUtility.FromJson<MetPlayerFile>(File.ReadAllText(FilePath));
                if (file?.items != null) items = file.items.Where(e => e != null && e.SteamId != 0).ToList();
            }
            catch (Exception e) { Debug.LogWarning("[AndroidExtras] met_players load: " + e.GetType().Name); }
        }

        private static void SaveLocked()
        {
            try { File.WriteAllText(FilePath, JsonUtility.ToJson(new MetPlayerFile { items = items })); }
            catch (Exception e) { Debug.LogWarning("[AndroidExtras] met_players save: " + e.GetType().Name); }
        }

        private static MetPlayerEntry? FindLocked(ulong id)
        {
            long sid = (long)id;
            for (int i = 0; i < items.Count; i++) if (items[i].SteamId == sid) return items[i];
            return null;
        }

        internal static void Record(ulong id, string name)
        {
            if (id == 0) return;
            lock (Lock)
            {
                EnsureLoaded();
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var e = FindLocked(id);
                if (e == null)
                {
                    e = new MetPlayerEntry { SteamId = (long)id, Name = name ?? "", Count = 1, FirstMs = now, LastMs = now };
                    items.Add(e);
                    Debug.Log("[AndroidExtras] meet new id=" + id + " name=" + (name ?? "") + " count=1");
                }
                else
                {
                    e.Count++;
                    e.LastMs = now;
                    if (!string.IsNullOrEmpty(name)) e.Name = name;
                    Debug.Log("[AndroidExtras] meet again id=" + id + " count=" + e.Count);
                }
                SaveLocked();
            }
        }

        internal static int GetCount(ulong id)
        {
            lock (Lock)
            {
                EnsureLoaded();
                var e = FindLocked(id);
                return e != null ? e.Count : 0;
            }
        }

        internal static List<MetPlayerEntry> Snapshot()
        {
            lock (Lock)
            {
                EnsureLoaded();
                var copy = new List<MetPlayerEntry>(items.Count);
                for (int i = 0; i < items.Count; i++)
                {
                    var e = items[i];
                    if (e == null || e.SteamId == 0) continue;
                    copy.Add(new MetPlayerEntry { SteamId = e.SteamId, Name = e.Name ?? "", Count = e.Count, FirstMs = e.FirstMs, LastMs = e.LastMs });
                }
                return copy;
            }
        }
        internal static void OnPersona(ulong id, string name)
        {
            if (id == 0 || string.IsNullOrEmpty(name)) return;
            lock (Lock)
            {
                EnsureLoaded();
                var e = FindLocked(id);
                if (e != null && e.Name != name)
                {
                    e.Name = name;
                    SaveLocked();
                }
            }
        }
    }

    /// <summary>房间/大厅成员追踪：每次进房间（或别人加入）给遇见次数 +1，同一房间停留期间只记一次。</summary>
    internal static class EncounterTracker
    {
        private static ulong lastRoom;
        private static float lastCheckAt = -10f;
        private static readonly HashSet<ulong> counted = new HashSet<ulong>();

        internal static void Tick()
        {
            try
            {
                ulong room = 0;
                try { room = ManagedSteamGameplay.CurrentRoomId; } catch { }
                // PE：Android 的 Steam 房间走 ManagedSteamGameplay，部分路径 CurrentRoomId 尚未赋值，
                // 但此时 OnlineManager.lobby 已经存在，用 lobby 实例作为房间标识兜底。
                if (room == 0 && OnlineManager.lobby != null)
                {
                    try { room = (ulong)(uint)OnlineManager.lobby.GetHashCode(); } catch { room = 0; }
                    if (room == 0) room = 1;
                }
                if (room == 0)
                {
                    if (lastRoom != 0)
                    {
                        lastRoom = 0;
                        counted.Clear();
                    }
                    return;
                }
                if (room != lastRoom)
                {
                    lastRoom = room;
                    counted.Clear();
                    lastCheckAt = -10f;
                }
                bool enabled = true;
                try
                {
                    var o = RainMeadow.rainMeadowOptions;
                    if (o != null) enabled = o.RecordMetPlayers.Value;
                }
                catch { }
                if (!enabled) return;
                if (Time.unscaledTime - lastCheckAt < 0.5f) return;
                lastCheckAt = Time.unscaledTime;
                ulong self = 0;
                try { self = FriendChatService.Session()?.SteamAccountId ?? 0; } catch { }
                var players = OnlineManager.players;
                if (players == null) return;
                for (int i = 0; i < players.Count; i++)
                {
                    var p = players[i];
                    if (p == null || p.isMe) continue;
                    ulong pid = 0;
                    if (p.id is SteamMatchmakingManager.SteamPlayerId sp)
                    {
                        try { pid = sp.steamID.m_SteamID; } catch { pid = 0; }
                    }
                    if (pid == 0 || pid == self) continue;
                    if (counted.Contains(pid)) continue;
                    counted.Add(pid);
                    string nm = "";
                    try { nm = p.id.GetPersonaName() ?? ""; } catch { }
                    MetPlayerStore.Record(pid, nm);
                    try { Moderation.AddRecent(new RecentPlayer(string.IsNullOrEmpty(nm) ? "Unknown User" : nm, pid, null)); } catch { }
                }
            }
            catch { }
        }
    }

    /// <summary>玩家资料卡片：原生 Futile 弹窗，覆盖 Arena 玩家列表 / 剧情玩家列表的信息按钮。</summary>
    internal sealed class SteamProfileDialog : Dialog
    {
        private static readonly Color ColTitle = new Color(0.96f, 0.96f, 0.99f);
        private static readonly Color ColWhite = new Color(0.95f, 0.95f, 0.95f);
        private static readonly Color ColYellow = new Color(1f, 0.90f, 0.35f);
        private static readonly Color ColGreen = new Color(0.42f, 0.86f, 0.45f);
        private static readonly Color ColCyan = new Color(0.42f, 0.86f, 0.88f);
        private static readonly Color ColRed = new Color(0.95f, 0.42f, 0.42f);
        private static readonly Color ColDim = new Color(0.62f, 0.62f, 0.68f);
        private static readonly Color ColHint = new Color(0.70f, 0.70f, 0.76f);

        private const float W = 760f;
        private const float H = 540f;
        private const float PadX = 28f;
        private const float PadY = 20f;
        private const float AvatarSize = 132f;
        private const float InfoX = 200f;
        private const float ValueX = 316f;
        private const float RowH = 34f;

        private static float lastOpenAt = -10f;
        private static readonly Dictionary<ulong, FAtlasElement> AvatarElements = new Dictionary<ulong, FAtlasElement>();
        private static readonly Dictionary<ulong, string> AvatarAtlasNames = new Dictionary<ulong, string>();
        private static readonly Dictionary<ulong, long> AvatarStamps = new Dictionary<ulong, long>();

        private readonly ulong id;
        private readonly string fallbackName;
        private readonly bool inGame;
        private readonly float openAt;

        private string lastSig = "";
        private float lastSigAt = -10f;
        private long lastVer = -1;
        private long avatarStamp = -1;
        private EResult lastAddResult = EResult.Invalid;
        private bool addSent;
        private float statusUntil = -1f;
        private string statusText = "";
        private string lastBtnState = "";
        private Color lastHintColor = ColHint;

        private MenuLabel? titleLabel;
        private MenuLabel? hintLabel;
        private SimpleButton? profileBtn;
        private SimpleButton? addBtn;
        private SimpleButton? closeBtn;
        private SimpleButton? friendsBtn;
        private FSprite? avatarSprite;
        private FSprite? avatarPlaceholder;
        private readonly List<MenuObject> infoNodes = new List<MenuObject>();
        private float avatarCx, avatarCy, infoTop;

        internal static void Open(ulong id, string fallbackName)
        {
            if (id == 0) return;
            try
            {
                var rw = Custom.rainWorld;
                var pm = rw != null ? rw.processManager : null;
                if (pm == null) return;
                if (Time.unscaledTime - lastOpenAt < 0.35f) return;
                lastOpenAt = Time.unscaledTime;
                var cur = pm.dialog;
                if (cur is SteamProfileDialog) return;
                if (cur != null || pm.upcomingProcess != null) return;
                if (pm.currentMainLoop is RainWorldGame game && game.pauseMenu == null)
                {
                    try { game.pauseMenu = new PauseMenu(pm, game); FriendChatService.PauseOpenedByFriend = true; }
                    catch { FriendChatService.PauseOpenedByFriend = false; }
                }
                pm.ShowDialog(new SteamProfileDialog(pm, id, fallbackName));
            }
            catch (Exception e)
            {
                Debug.Log("[profile] open fail " + e.GetType().Name);
            }
        }

        internal SteamProfileDialog(ProcessManager manager, ulong id, string fallbackName)
            : base("", new Vector2(W, H), manager)
        {
            this.id = id;
            this.fallbackName = fallbackName ?? "";
            openAt = Time.unscaledTime;
            try { inGame = manager.currentMainLoop is RainWorldGame; } catch { }
            if (!string.IsNullOrEmpty(this.fallbackName)) SteamProfileStore.CacheName(id, this.fallbackName);

            float cx = pos.x + size.x / 2f;
            float top = pos.y + size.y - PadY;

            titleLabel = NewLabel(cx, top - 14f, "", 1.6f, ColTitle);
            titleLabel.label.alignment = FLabelAlignment.Center;
            titleLabel.label.anchorX = 0.5f;
            dialogPage.subObjects.Add(titleLabel);

            avatarCx = pos.x + PadX + 10f + AvatarSize / 2f;
            avatarCy = top - 40f - AvatarSize / 2f;
            avatarPlaceholder = new FSprite("pixel", true);
            avatarPlaceholder.color = new Color(0.45f, 0.45f, 0.50f);
            avatarPlaceholder.alpha = 0.45f;
            avatarPlaceholder.scaleX = AvatarSize;
            avatarPlaceholder.scaleY = AvatarSize;
            avatarPlaceholder.SetPosition(new Vector2(avatarCx, avatarCy));
            (dialogPage as MenuObject).Container.AddChild(avatarPlaceholder);

            infoTop = top - 46f;
            float btnY = pos.y + PadY + 4f;
            var p1 = new Vector2(pos.x + PadX, btnY);
            profileBtn = new SimpleButton(this, dialogPage, Translate("Open profile"), "SP_PROFILE", p1, new Vector2(160f, 32f));
            profileBtn.lastPos = p1;
            dialogPage.subObjects.Add(profileBtn);

            var p2 = new Vector2(pos.x + PadX + 172f, btnY);
            addBtn = new SimpleButton(this, dialogPage, Translate("Add friend"), "SP_ADD", p2, new Vector2(160f, 32f));
            addBtn.lastPos = p2;
            dialogPage.subObjects.Add(addBtn);

            var p3 = new Vector2(pos.x + size.x - PadX - 140f - 12f - 160f, btnY);
            friendsBtn = new SimpleButton(this, dialogPage, Translate("Open friends"), "SP_FRIENDS", p3, new Vector2(160f, 32f));
            friendsBtn.lastPos = p3;
            dialogPage.subObjects.Add(friendsBtn);

            var pClose = new Vector2(pos.x + size.x - PadX - 140f, btnY);
            closeBtn = new SimpleButton(this, dialogPage, Translate("Close"), "SP_CLOSE", pClose, new Vector2(140f, 32f));
            closeBtn.lastPos = pClose;
            dialogPage.subObjects.Add(closeBtn);

            hintLabel = NewLabel(cx, pos.y + 112f, "", 0.95f, ColHint);
            hintLabel.label.alignment = FLabelAlignment.Center;
            hintLabel.label.anchorX = 0.5f;
            dialogPage.subObjects.Add(hintLabel);

            try
            {
                string tip = FunTips.Pick();
                if (!string.IsNullOrEmpty(tip))
                {
                    var tipLabel = NewLabel(cx, pos.y + 164f, tip, 1.08f, new Color(0.72f, 0.72f, 0.78f));
                    tipLabel.label.alignment = FLabelAlignment.Center;
                    tipLabel.label.anchorX = 0.5f;
                    dialogPage.subObjects.Add(tipLabel);
                }
            }
            catch { }

            RebuildInfo();
            RefreshAvatar();
            try { SteamProfileStore.Request(FriendChatService.Session(), id); } catch { }
        }

        private MenuLabel NewLabel(float x, float y, string text, float scale, Color color)
        {
            var label = new MenuLabel(this, dialogPage, text ?? "", Vector2.zero, new Vector2(0f, 0f), false, null);
            label.label.scale = scale;
            label.label.color = color;
            label.label.alignment = FLabelAlignment.Left;
            label.label.anchorX = 0f;
            label.label.anchorY = 0.5f;
            var p = new Vector2(x, y);
            label.pos = p;
            label.lastPos = p;
            return label;
        }

        private void RemoveNode(MenuObject o)
        {
            try
            {
                dialogPage.subObjects.Remove(o);
                if (o is SelectableMenuObject sel) { try { dialogPage.selectables.Remove(sel); } catch { } }
                o.RemoveSprites();
            }
            catch { }
        }

        private MenuLabel AddInfoRow(string labelKey, string value, float y, Color valueCol)
        {
            var l = NewLabel(pos.x + InfoX, y, Translate(labelKey), 0.95f, ColHint);
            dialogPage.subObjects.Add(l);
            infoNodes.Add(l);
            var v = NewLabel(pos.x + ValueX, y, string.IsNullOrEmpty(value) ? "—" : value, 1.0f, valueCol);
            dialogPage.subObjects.Add(v);
            infoNodes.Add(v);
            return v;
        }

        private void RebuildInfo()
        {
            foreach (var o in infoNodes) RemoveNode(o);
            infoNodes.Clear();

            var d = SteamProfileStore.Get(id);
            string name = !string.IsNullOrEmpty(d.Name) ? d.Name : (!string.IsNullOrEmpty(fallbackName) ? fallbackName : id.ToString());
            if (titleLabel != null) titleLabel.label.text = name;

            // 能在这个界面里点开某玩家信息，说明对方就在当前房间/游戏里，统一显示为游戏内
            string stateText = Translate("In Rain World");
            Color stateCol = ColCyan;

            float y = infoTop;
            AddInfoRow("Status", stateText, y, stateCol); y -= RowH;
            AddInfoRow("Level", d.Level >= 0 ? d.Level.ToString() : "—", y, ColWhite); y -= RowH;
            AddInfoRow("Region", d.Location, y, ColWhite); y -= RowH;
            string member = d.MemberSince;
            if (string.IsNullOrEmpty(member) && d.CreatedUnix > 0)
            {
                try
                {
                    member = DateTimeOffset.FromUnixTimeSeconds(d.CreatedUnix).ToLocalTime().ToString("yyyy-MM-dd");
                }
                catch { member = ""; }
            }
            AddInfoRow("Member since", member, y, ColWhite); y -= RowH;
            AddInfoRow("Real name", d.RealName, y, ColWhite); y -= RowH;
            AddInfoRow("SteamID64", id.ToString(), y, ColWhite); y -= RowH;
            string bio = d.Summary ?? "";
            if (bio.Length > 46) bio = bio.Substring(0, 46) + "…";
            AddInfoRow("Bio", bio, y, ColWhite); y -= RowH;
            int met = 0;
            try { met = MetPlayerStore.GetCount(id); } catch { }
            AddInfoRow("Met count", met.ToString(), y, met > 0 ? ColWhite : ColDim);
        }

        private static FAtlasElement? GetAvatarElement(ulong id)
        {
            try
            {
                string path = SteamProfileStore.AvatarPath(id);
                if (!File.Exists(path)) return null;
                long stamp = File.GetLastWriteTimeUtc(path).Ticks;
                lock (AvatarElements)
                {
                    if (AvatarStamps.TryGetValue(id, out long st) && st == stamp && AvatarElements.TryGetValue(id, out var cached))
                        return cached;
                }
                byte[] bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes))
                {
                    UnityEngine.Object.Destroy(tex);
                    return null;
                }
                string atlasName = "peavatar_" + id + "_" + stamp;
                lock (AvatarElements)
                {
                    if (AvatarAtlasNames.TryGetValue(id, out string? oldName) && !string.IsNullOrEmpty(oldName) && oldName != atlasName)
                    {
                        try { Futile.atlasManager.UnloadAtlas(oldName); } catch { }
                    }
                    AvatarAtlasNames[id] = atlasName;
                }
                var atlas = Futile.atlasManager.LoadAtlasFromTexture(atlasName, tex, false);
                if (atlas == null || atlas.elements.Count == 0) return null;
                var el = atlas.elements[0];
                lock (AvatarElements)
                {
                    AvatarElements[id] = el;
                    AvatarStamps[id] = stamp;
                }
                return el;
            }
            catch (Exception e)
            {
                Debug.Log("[profile] avatar tex fail " + e.GetType().Name);
                return null;
            }
        }

        private void RefreshAvatar()
        {
            long stamp = 0;
            try
            {
                string p = SteamProfileStore.AvatarPath(id);
                if (File.Exists(p)) stamp = File.GetLastWriteTimeUtc(p).Ticks;
            }
            catch { }
            if (stamp == avatarStamp) return;
            avatarStamp = stamp;
            if (avatarSprite != null)
            {
                try { avatarSprite.RemoveFromContainer(); } catch { }
                avatarSprite = null;
            }
            if (stamp == 0) return;
            var el = GetAvatarElement(id);
            if (el == null) return;
            try
            {
                float sz = Mathf.Max(1f, Mathf.Max(el.sourceSize.x, el.sourceSize.y));
                float scale = AvatarSize / sz;
                avatarSprite = new FSprite(el);
                avatarSprite.scaleX = scale;
                avatarSprite.scaleY = scale;
                avatarSprite.SetPosition(new Vector2(avatarCx, avatarCy));
                (dialogPage as MenuObject).Container.AddChild(avatarSprite);
                if (avatarPlaceholder != null) avatarPlaceholder.isVisible = false;
            }
            catch (Exception e) { Debug.Log("[profile] avatar sprite fail " + e.GetType().Name); }
        }

        private void UpdateHint()
        {
            if (hintLabel == null) return;
            string hint;
            bool avatarDisabled = false;
            try { var o = RainMeadow.rainMeadowOptions; avatarDisabled = o != null && !o.DownloadPlayerAvatars.Value; } catch { }
            bool hasAvatar = false;
            try { hasAvatar = File.Exists(SteamProfileStore.AvatarPath(id)); } catch { }
            bool downloading = false;
            bool queued = false;
            bool avatarFailed = false;
            try
            {
                downloading = SteamProfileStore.IsAvatarDownloading(id);
                queued = hasAvatar ? false : SteamProfileStore.IsAvatarQueued(id);
                avatarFailed = hasAvatar ? false : SteamProfileStore.AvatarRecentlyFailed(id);
            }
            catch { }
            if (!string.IsNullOrEmpty(statusText) && Time.unscaledTime < statusUntil) hint = statusText;
            else if (avatarDisabled && !hasAvatar) hint = Translate("Avatar download is disabled in settings");
            else if (!hasAvatar && (downloading || queued)) hint = Translate("Downloading avatar...");
            else if (!hasAvatar && avatarFailed) hint = Translate("Avatar download failed");
            else
            {
                var d = SteamProfileStore.Get(id);
                if (d.ProfileState == 2 || string.Equals(d.PrivacyState, "private", StringComparison.OrdinalIgnoreCase))
                    hint = Translate("Profile is private or unavailable");
                else if (Time.unscaledTime - openAt < 6f) hint = Translate("Fetching profile...");
                else hint = "";
            }
            if (hintLabel.label.text != hint) hintLabel.label.text = hint;
        }

        private void UpdateAddButton()
        {
            if (addBtn == null) return;
            string txt; HSLColor col;
            EFriendRelationship lastRel = EFriendRelationship.None;
            var grey = new HSLColor(0f, 0f, 0.55f);
            var green = new HSLColor(120f, 0.55f, 0.55f);
            var normal = new HSLColor(0f, 0f, 0.92f);
            try
            {
                var s = FriendChatService.Session();
                var rel = s != null ? s.RelationshipOf(id) : EFriendRelationship.None;
                lastRel = rel;
                bool self = s != null && s.SteamAccountId == id;
                if (self) { txt = Translate("Cannot add self"); col = grey; }
                else if (rel == EFriendRelationship.Friend) { txt = Translate("Already friends"); col = grey; }
                else if (addSent) { txt = Translate("Request sent"); col = green; }
                else if (rel == EFriendRelationship.RequestInitiator) { txt = Translate("Request sent"); col = grey; }
                else if (rel == EFriendRelationship.RequestRecipient) { txt = Translate("Accept"); col = green; }
                else { txt = Translate("Add friend"); col = normal; }
            }
            catch { txt = Translate("Add friend"); col = normal; }
            string key = txt + "|" + lastRel + "|" + addSent;
            if (key == lastBtnState) return;
            lastBtnState = key;
            addBtn.menuLabel.label.text = txt;
            addBtn.labelColor = col;
        }

        public override void Update()
        {
            PeDialogTouch.Tick(this, dialogPage);
            if (manager.currentMainLoop is RainWorldGame)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) { FriendChatService.CloseFriendUI(manager); return; }
                mouseDown = Input.GetMouseButton(0);
                lastMouseDown = mouseDown;
                holdButton = false;
                lastHoldButton = false;
            }
            base.Update();
            if (manager.currentMainLoop is RainWorldGame)
            {
                mouseDown = false;
                lastMouseDown = true;
                holdButton = false;
                lastHoldButton = false;
            }
            try
            {
                long v = SteamProfileStore.GetVersion(id);
                if (v != lastVer)
                {
                    lastVer = v;
                    RebuildInfo();
                }
                RefreshAvatar();
                UpdateHint();
                UpdateAddButton();
                if (SteamProfileStore.HasAddResult(id, out EResult ar) && ar != lastAddResult)
                {
                    lastAddResult = ar;
                    if (ar == EResult.OK)
                    {
                        addSent = true;
                        Flash(Translate("Request sent"));
                    }
                    else if (ar == EResult.Fail || ar == EResult.InvalidState || ar == EResult.AccessDenied)
                    {
                        Flash(Translate("Add failed") + " (" + ar + ")");
                    }
                    else
                    {
                        addSent = true;
                        Flash(Translate("Request sent") + " (" + ar + ")");
                    }
                }
            }
            catch { }
        }

        private void Flash(string text)
        {
            statusText = text;
            statusUntil = Time.unscaledTime + 5f;
            UpdateHint();
        }

        public override void Singal(MenuObject sender, string message)
        {
            if (message == lastSig && Time.unscaledTime - lastSigAt < 0.25f) return;
            lastSig = message;
            lastSigAt = Time.unscaledTime;
            if (message == "SP_PROFILE")
            {
                try { Application.OpenURL("https://steamcommunity.com/profiles/" + id); } catch { }
                return;
            }
            if (message == "SP_ADD")
            {
                var s = FriendChatService.Session();
                if (s == null) { Flash(Translate("Steam is not signed in.")); return; }
                if (s.SteamAccountId == id) { Flash(Translate("Cannot add self")); return; }
                try
                {
                    var rel = s.RelationshipOf(id);
                    if (rel == EFriendRelationship.Friend) { Flash(Translate("Already friends")); return; }
                    bool ok = s.AddFriend(id);
                    if (ok)
                    {
                        addSent = true;
                        if (rel == EFriendRelationship.RequestRecipient) FriendRequestStore.Mark(id, 1);
                        Flash(Translate("Request sent"));
                    }
                    else Flash(Translate("Add failed"));
                }
                catch { Flash(Translate("Add failed")); }
                return;
            }
            if (message == "SP_FRIENDS")
            {
                try { manager.StopSideProcess(this); } catch { }
                try { FriendChatService.OpenFriendUI(manager, manager.currentMainLoop as RainWorldGame); } catch { }
                return;
            }
            if (message == "SP_CLOSE")
            {
                FriendChatService.CloseFriendUI(manager);
                return;
            }
            base.Singal(sender, message);
        }
    }

    /// <summary>好友申请列表：未处理项跨重启保留，同意 / 拒绝按钮。</summary>
    internal sealed class FriendRequestDialog : Dialog
    {
        private static readonly Color ColTitle = new Color(0.96f, 0.96f, 0.99f);
        private static readonly Color ColWhite = new Color(0.95f, 0.95f, 0.95f);
        private static readonly Color ColHint = new Color(0.70f, 0.70f, 0.76f);
        private static readonly Color ColDim = new Color(0.62f, 0.62f, 0.68f);

        private const float W = 840f;
        private const float H = 520f;
        private const float PadX = 28f;
        private const float PadY = 20f;
        private const float RowH = 38f;
        private const float ButtonW = 86f;
        private const float ButtonH = 26f;

        private readonly bool inGame;
        private readonly SteamLobbySession? session;
        private string lastSig = "";
        private float lastSigAt = -10f;
        private long lastVer = -1;
        private int lastCount = -1;
        private string statusText = "";
        private float statusUntil = -1f;

        private readonly List<FriendRequestEntry> requests = new List<FriendRequestEntry>();
        private readonly List<(MenuLabel name, MenuLabel level, MenuLabel time, SimpleButton acc, SimpleButton dec, FSprite sep)> rows
            = new List<(MenuLabel, MenuLabel, MenuLabel, SimpleButton, SimpleButton, FSprite)>();

        private MenuLabel? countLabel;
        private MenuLabel? hintLabel;
        private float listTop, listBottom, rowStartY;
        private int visibleRows = 1;
        private int scrollIndex;
        private bool pageDirty = true;
        private float dragAccum;

        internal FriendRequestDialog(ProcessManager manager)
            : base("", new Vector2(W, H), manager)
        {
            try { inGame = manager.currentMainLoop is RainWorldGame; } catch { }
            session = FriendChatService.Session();
            float cx = pos.x + size.x / 2f;
            float top = pos.y + size.y - PadY;

            var title = NewLabel(cx, top - 14f, Translate("Friend requests"), 1.8f, ColTitle);
            title.label.alignment = FLabelAlignment.Center;
            title.label.anchorX = 0.5f;
            dialogPage.subObjects.Add(title);
            top -= 44f;

            countLabel = NewLabel(cx, top - 10f, "", 1.1f, ColHint);
            countLabel.label.alignment = FLabelAlignment.Center;
            countLabel.label.anchorX = 0.5f;
            dialogPage.subObjects.Add(countLabel);
            top -= 30f;

            hintLabel = NewLabel(cx, top - 10f, "", 0.95f, ColHint);
            hintLabel.label.alignment = FLabelAlignment.Center;
            hintLabel.label.anchorX = 0.5f;
            dialogPage.subObjects.Add(hintLabel);
            top -= 28f;

            var line = new FSprite("pixel", true);
            line.color = new Color(0.72f, 0.72f, 0.78f);
            line.alpha = 0.5f;
            line.scaleX = size.x - PadX * 2f;
            line.scaleY = 2f;
            line.SetPosition(new Vector2(cx, top));
            (dialogPage as MenuObject).Container.AddChild(line);
            top -= 14f;

            listTop = top;
            listBottom = pos.y + PadY + 48f;
            float listH = Mathf.Max(RowH, listTop - listBottom);
            visibleRows = Mathf.Max(1, Mathf.FloorToInt(listH / RowH));
            rowStartY = listTop - RowH / 2f - 2f;

            var closePos = new Vector2(pos.x + size.x - PadX - 150f, pos.y + PadY + 4f);
            var closeButton = new SimpleButton(this, dialogPage, Translate("Close"), "FRQ_CLOSE", closePos, new Vector2(150f, 30f));
            closeButton.lastPos = closePos;
            dialogPage.subObjects.Add(closeButton);

            RebuildRows();
        }

        private MenuLabel NewLabel(float x, float y, string text, float scale, Color color)
        {
            var label = new MenuLabel(this, dialogPage, text ?? "", Vector2.zero, new Vector2(0f, 0f), false, null);
            label.label.scale = scale;
            label.label.color = color;
            label.label.alignment = FLabelAlignment.Left;
            label.label.anchorX = 0f;
            label.label.anchorY = 0.5f;
            var p = new Vector2(x, y);
            label.pos = p;
            label.lastPos = p;
            return label;
        }

        private void RemoveNode(MenuObject o)
        {
            try
            {
                dialogPage.subObjects.Remove(o);
                if (o is SelectableMenuObject sel) { try { dialogPage.selectables.Remove(sel); } catch { } }
                o.RemoveSprites();
            }
            catch { }
        }

        private void ClearRows()
        {
            foreach (var r in rows)
            {
                RemoveNode(r.name); RemoveNode(r.level); RemoveNode(r.time);
                RemoveNode(r.acc); RemoveNode(r.dec);
                try { r.sep.RemoveFromContainer(); } catch { }
            }
            rows.Clear();
        }

        private string Ago(long timeMs)
        {
            var d = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(timeMs);
            if (d.TotalSeconds < 60) return Translate("just now");
            if (d.TotalMinutes < 60) return string.Format(Translate("{0} minutes ago"), (int)d.TotalMinutes);
            if (d.TotalHours < 24) return string.Format(Translate("{0} hours ago"), (int)d.TotalHours);
            return string.Format(Translate("{0} days ago"), (int)d.TotalDays);
        }

        private void RebuildRows()
        {
            requests.Clear();
            try { requests.AddRange(FriendRequestStore.Pending()); } catch { }
            lastCount = requests.Count;
            pageDirty = true;
            try
            {
                var s = FriendChatService.Session();
                foreach (var e in requests)
                {
                    ulong rid = (ulong)e.SteamId;
                    try { SteamProfileStore.Request(s, rid, false); } catch { }
                }
            }
            catch { }
        }

        private void BuildPage()
        {
            ClearRows();
            if (countLabel != null)
                countLabel.label.text = requests.Count == 0 ? Translate("No pending friend requests") : (Translate("Friend requests") + " " + requests.Count);
            if (hintLabel != null)
                hintLabel.label.text = (!string.IsNullOrEmpty(statusText) && Time.unscaledTime < statusUntil) ? statusText : "";

            int max = Mathf.Max(0, requests.Count - visibleRows);
            scrollIndex = Mathf.Clamp(scrollIndex, 0, max);

            float left = pos.x + PadX;
            float width = size.x - PadX * 2f;
            for (int i = 0; i < visibleRows; i++)
            {
                int idx = scrollIndex + i;
                if (idx >= requests.Count) break;
                var e = requests[idx];
                ulong rid = (ulong)e.SteamId;
                float y = rowStartY - i * RowH;

                var pdata = SteamProfileStore.Get(rid);
                string nm = !string.IsNullOrEmpty(e.Name) ? e.Name : (!string.IsNullOrEmpty(pdata.Name) ? pdata.Name : rid.ToString());
                var name = NewLabel(left + 4f, y, nm, 1.02f, ColWhite);
                dialogPage.subObjects.Add(name);

                string lvl = pdata.Level >= 0 ? "Lv " + pdata.Level : "--";
                var level = NewLabel(left + 360f, y, lvl, 1.0f, pdata.Level >= 0 ? ColWhite : ColDim);
                dialogPage.subObjects.Add(level);

                var time = NewLabel(left + 452f, y, Ago(e.TimeMs), 0.9f, ColHint);
                dialogPage.subObjects.Add(time);

                float decX = left + width - ButtonW - 4f;
                var decPos = new Vector2(decX, y - ButtonH / 2f);
                var dec = new SimpleButton(this, dialogPage, Translate("Decline"), "FRQ_DEC_" + idx, decPos, new Vector2(ButtonW, ButtonH));
                dec.lastPos = decPos;
                dec.labelColor = new HSLColor(0f, 0.70f, 0.55f);
                dialogPage.subObjects.Add(dec);

                var accPos = new Vector2(decX - ButtonW - 8f, y - ButtonH / 2f);
                var acc = new SimpleButton(this, dialogPage, Translate("Accept"), "FRQ_ACC_" + idx, accPos, new Vector2(ButtonW, ButtonH));
                acc.lastPos = accPos;
                acc.labelColor = new HSLColor(120f, 0.55f, 0.55f);
                dialogPage.subObjects.Add(acc);

                var sep = new FSprite("pixel", true);
                sep.color = new Color(0.55f, 0.55f, 0.62f);
                sep.alpha = 0.22f;
                sep.scaleX = width - 8f;
                sep.scaleY = 1f;
                sep.SetPosition(new Vector2(pos.x + size.x / 2f, y - RowH / 2f + 1f));
                (dialogPage as MenuObject).Container.AddChild(sep);

                rows.Add((name, level, time, acc, dec, sep));
            }
        }

        public override void Update()
        {
            PeDialogTouch.Tick(this, dialogPage);
            if (inGame && manager.currentMainLoop is RainWorldGame)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) { FriendChatService.CloseFriendUI(manager); return; }
                mouseDown = Input.GetMouseButton(0);
                lastMouseDown = mouseDown;
                holdButton = false;
                lastHoldButton = false;
            }
            base.Update();
            if (inGame && manager.currentMainLoop is RainWorldGame)
            {
                mouseDown = false;
                lastMouseDown = true;
                holdButton = false;
                lastHoldButton = false;
            }
            try
            {
                long v = FriendRequestStore.Version;
                long v2 = 0;
                foreach (var e in requests) { v2 += SteamProfileStore.GetVersion((ulong)e.SteamId); }
                if (v != lastVer || pageDirty)
                {
                    lastVer = v;
                    RebuildRows();
                }
                if (pageDirty)
                {
                    pageDirty = false;
                    BuildPage();
                }
                if (hintLabel != null)
                {
                    string h = (!string.IsNullOrEmpty(statusText) && Time.unscaledTime < statusUntil) ? statusText : "";
                    if (hintLabel.label.text != h) hintLabel.label.text = h;
                }
                if (requests.Count <= visibleRows) return;
                float step = 0f;
                if (Input.touchCount > 0)
                {
                    var t = Input.GetTouch(0);
                    if (t.phase == TouchPhase.Moved) dragAccum += t.deltaPosition.y;
                    else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) dragAccum = 0f;
                    if (Mathf.Abs(dragAccum) > 48f) { step += dragAccum > 0 ? 1 : -1; dragAccum = 0f; }
                }
                if (Input.GetKeyDown(KeyCode.UpArrow)) step -= 1;
                if (Input.GetKeyDown(KeyCode.DownArrow)) step += 1;
                if (step != 0f)
                {
                    int max = Mathf.Max(0, requests.Count - visibleRows);
                    int next = Mathf.Clamp(scrollIndex + (step > 0 ? 1 : -1), 0, max);
                    if (next != scrollIndex) { scrollIndex = next; BuildPage(); }
                }
            }
            catch { }
        }

        public override void Singal(MenuObject sender, string message)
        {
            if (message == lastSig && Time.unscaledTime - lastSigAt < 0.25f) return;
            lastSig = message;
            lastSigAt = Time.unscaledTime;
            if (message == "FRQ_CLOSE")
            {
                try { manager.StopSideProcess(this); } catch { }
                try { manager.ShowDialog(new FriendListDialog(manager)); } catch { }
                return;
            }
            if (message.StartsWith("FRQ_ACC_", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(message.Substring("FRQ_ACC_".Length), out idx) && idx >= 0 && idx < requests.Count)
                {
                    var e = requests[idx];
                    ulong rid = (ulong)e.SteamId;
                    var s = FriendChatService.Session();
                    bool ok = false;
                    try { ok = s != null && s.AddFriend(rid); } catch { }
                    FriendRequestStore.Mark(rid, 1);
                    statusText = ok ? Translate("Accepted, confirm in Steam if needed") : Translate("Add failed");
                    statusUntil = Time.unscaledTime + 5f;
                    RebuildRows();
                }
                return;
            }
            if (message.StartsWith("FRQ_DEC_", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(message.Substring("FRQ_DEC_".Length), out idx) && idx >= 0 && idx < requests.Count)
                {
                    var e = requests[idx];
                    ulong rid = (ulong)e.SteamId;
                    var s = FriendChatService.Session();
                    bool ok = false;
                    try { ok = s != null && s.IgnoreFriend(rid); } catch { }
                    FriendRequestStore.Mark(rid, 2);
                    statusText = ok ? Translate("Declined (ignored on Steam)") : Translate("Decline failed");
                    statusUntil = Time.unscaledTime + 5f;
                    RebuildRows();
                }
                return;
            }
            base.Singal(sender, message);
        }
    }
}
#endif
