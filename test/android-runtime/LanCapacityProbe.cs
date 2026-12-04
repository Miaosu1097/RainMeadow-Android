// include: Online/Matchmaking/LANPlayerName.cs
// include: Online/Matchmaking/Packets/RequestJoinPacket.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RainMeadow;

var manager = new LANMatchmakingManager { maxplayercount = 2 };
var owner = new OnlinePlayer("owner");
var accepted = new OnlinePlayer("accepted");
var pending = new OnlinePlayer("pending");
var next = new OnlinePlayer("next");
OnlineManager.lobby = new Lobby { isOwner = true, participants = { owner } };
OnlineManager.players.Add(owner);
MatchmakingManager.instances[MatchmakingManager.MatchMakingDomain.LAN] = manager;

Request(pending);
bool reserved = OnlineManager.players.Contains(pending) && !OnlineManager.lobby.participants.Contains(pending);
Request(next);
bool pendingHoldsSeat = !OnlineManager.players.Contains(next);
OnlineManager.players.Remove(pending);
OnlineManager.players.Remove(next);
Request(next);
bool releasedSeatCanBeUsed = OnlineManager.players.Remove(next);

Request(accepted);
OnlineManager.lobby.participants.Add(accepted);
var joinsBeforeRetry = OnlineManager.players.Count;
Request(accepted);
bool acceptedRetryKeepsSeat = OnlineManager.players.Count == joinsBeforeRetry;
Request(next);
bool acceptedHoldsSeat = !OnlineManager.players.Contains(next);

Console.WriteLine($"reserved: {reserved}, pending holds seat: {pendingHoldsSeat}, released seat reusable: {releasedSeatCanBeUsed}, retry stable: {acceptedRetryKeepsSeat}, accepted holds seat: {acceptedHoldsSeat}");
return reserved && pendingHoldsSeat && releasedSeatCanBeUsed && acceptedRetryKeepsSeat && acceptedHoldsSeat ? 0 : 1;

static void Request(OnlinePlayer guest)
{
    Packet.processingPlayer = guest;
    new RequestJoinPacket(guest.id.name).Process();
}

namespace MonoMod.Utils
{
    public static class BinaryExtensions
    {
        public static void WriteNullTerminatedString(this BinaryWriter writer, string value) => writer.Write(value);
        public static string ReadNullTerminatedString(this BinaryReader reader) => reader.ReadString();
    }
}

namespace RainMeadow
{
    public abstract class Packet
    {
        public enum Type { RequestJoin }
        public abstract Type type { get; }
        public static OnlinePlayer processingPlayer = null!;
        public virtual void Process() { }
        public virtual void Serialize(BinaryWriter writer) { }
        public virtual void Deserialize(BinaryReader reader) { }
    }

    public sealed class PlayerId { public string name = ""; }
    public sealed class OnlinePlayer
    {
        public OnlinePlayer(string name) => id = new PlayerId { name = name };
        public readonly PlayerId id;
        public bool isMe;
        public bool hasLeft;
    }

    public class MatchmakingManager
    {
        public enum MatchMakingDomain { LAN }
        public static MatchMakingDomain currentDomain = MatchMakingDomain.LAN;
        public static Dictionary<MatchMakingDomain, LANMatchmakingManager> instances = new();
    }

    public sealed class LANMatchmakingManager : MatchmakingManager
    {
        public int maxplayercount;
        public void RejectFullLobby(OnlinePlayer guest) { }
        public void SendObservedEndpoint(OnlinePlayer player) { }
        public void AcknoledgeLANPlayer(OnlinePlayer player)
        {
            if (!OnlineManager.players.Contains(player)) OnlineManager.players.Add(player);
        }
    }

    public sealed class GameMode { public string value = "Meadow"; }
    public sealed class Lobby
    {
        public bool isOwner;
        public bool hasPassword;
        public readonly GameMode gameModeType = new();
        public readonly List<OnlinePlayer> participants = new();
    }

    public static class OnlineManager
    {
        public static Lobby? lobby;
        public static readonly List<OnlinePlayer> players = new();
        public static readonly NetIO netIO = new();
    }

    public sealed class NetIO
    {
        public enum SendType { Reliable }
        public readonly List<(OnlinePlayer player, object packet)> sent = new();
        public void SendP2P(OnlinePlayer player, object packet, SendType mode) => sent.Add((player, packet));
    }

    public sealed class JoinLobbyPacket
    {
        public JoinLobbyPacket(int max, string name, bool password, string mode, int players, params string[] mods) { }
    }
    public static class RainMeadow
    {
        public static void DebugMe() { }
        public static void Debug(object value) { }
    }
    public static class RainMeadowModManager
    {
        public static string[] GetRequiredMods() => Array.Empty<string>();
        public static string[] GetBannedMods() => Array.Empty<string>();
        public static string[] GetWhitelistedMods() => Array.Empty<string>();
        public static string ModArrayToString(string[] entries) => string.Join(",", entries);
    }
}
