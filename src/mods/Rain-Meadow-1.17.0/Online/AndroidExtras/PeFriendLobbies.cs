using System;
using System.Collections.Generic;
#if MEADOW_STEAM_PROBE
using SteamKit2;
#endif
namespace RainMeadow
{
    internal static class PeFriendLobbies
    {
        internal static void CollectFriendNames(HashSet<string> names)
        {
#if MEADOW_STEAM_PROBE
            try { SteamBrowserSession.Current?.CollectFriendNames(names); } catch { }
#endif
        }
        internal static void RefreshStatuses(LobbyInfo[]? infos)
        {
            if (infos == null) return;
            try
            {
#if MEADOW_STEAM_PROBE
                var session = SteamBrowserSession.Current;
                if (session == null || !session.IsConnected)
                {
                    for (int i = 0; i < infos.Length; i++) { if (infos[i] != null) { infos[i].peFriendCreated = false; infos[i].peFriendJoined = false; } }
                    return;
                }
                session.RequestFriendRichPresenceIfDue();
                var friendNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                session.CollectFriendNames(friendNames);
                var friendLobbyIds = new Dictionary<ulong, ulong>();
                session.CollectFriendLobbyIds(friendLobbyIds);
                var friendLobbySet = new HashSet<ulong>();
                foreach (var kv in friendLobbyIds) if (kv.Value != 0) friendLobbySet.Add(kv.Value);
                for (int i = 0; i < infos.Length; i++)
                {
                    var info = infos[i]; if (info == null) continue;
                    bool created = false, joined = false;
                    if (info is ManagedSteamLobbyInfo managed)
                    {
                        if (managed.OwnerSteamId != 0)
                            created = session.RelationshipOf(managed.OwnerSteamId) == EFriendRelationship.Friend;
                        else if (!string.IsNullOrEmpty(managed.OwnerName))
                            created = friendNames.Contains(managed.OwnerName);
                        if (!created) joined = friendLobbySet.Contains(managed.LobbyId);
                    }
                    else if (info is SteamLobbyInfo steamLobby)
                    {
                        try
                        {
                            var owner = Steamworks.SteamMatchmaking.GetLobbyOwner(steamLobby.iD);
                            if (owner.IsValid() && owner.m_SteamID != 0)
                                created = Steamworks.SteamFriends.GetFriendRelationship(owner) == Steamworks.EFriendRelationship.k_EFriendRelationshipFriend;
                        }
                        catch { }
                    }
                    info.peFriendCreated = created;
                    info.peFriendJoined = !created && joined;
                }
#else
                for (int i = 0; i < infos.Length; i++) { if (infos[i] != null) { infos[i].peFriendCreated = false; infos[i].peFriendJoined = false; } }
#endif
            }
            catch { }
        }
    }
}
