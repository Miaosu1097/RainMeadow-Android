#if MEADOW_STEAM_PROBE
namespace RainMeadow;

internal sealed class ManagedSteamLobbyInfo : LobbyInfo
{
    internal readonly ulong LobbyId;
    internal readonly ulong OwnerSteamId;
    internal readonly string OwnerName;

    internal ManagedSteamLobbyInfo(SteamLobbySummary room) : base(
        Utils.GetTranslatedLobbyName(room.Name), room.Mode, room.Players, room.HasPassword,
        room.Capacity, room.RequiredMods, room.BannedMods, room.Campaign, room.WhitelistMods)
    {
        LobbyId = room.Id;
        OwnerSteamId = room.OwnerSteamId;
        OwnerName = room.Name;
        pinned = room.Pinned;
    }
    public override MatchmakingManager.MatchMakingDomain domain => MatchmakingManager.MatchMakingDomain.Steam;
    protected override object[] JoinCodeArgs => new object[] { LobbyId };
}
#endif
