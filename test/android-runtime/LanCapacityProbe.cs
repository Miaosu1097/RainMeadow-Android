// include: Online/Matchmaking/LANPlayerName.cs
// include: Online/Matchmaking/Packets/RequestJoinPacket.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RainMeadow;
#if !RAIN_MEADOW_ANDROID
using System.Reflection;
using System.Runtime.Serialization;

internal sealed class DesktopJoinResult : LANMatchmakingManager
{
    public override void JoinLobby(bool success, string failReason = "") => OnLobbyJoinedEvent(success, failReason);

    static int Main()
    {
        // The installed mod's logger uses Unity's clock. Suppress it in this standalone process.
        var options = typeof(Lobby).Assembly.GetType("RainMeadow.RainMeadow").GetField("rainMeadowOptions");
        var config = FormatterServices.GetUninitializedObject(options.FieldType);
        var level = options.FieldType.GetField("CurrentLogLevel");
        var entry = FormatterServices.GetUninitializedObject(level.FieldType);
        var value = level.FieldType.GetField("_typedValue", BindingFlags.Instance | BindingFlags.NonPublic);
        value.SetValue(entry, Enum.ToObject(value.FieldType, 99));
        level.SetValue(config, entry);
        options.SetValue(null, config);

        MatchmakingManager.instances[MatchmakingManager.MatchMakingDomain.LAN] = new DesktopJoinResult();
        string reason = null;
        MatchmakingManager.OnLobbyJoined += (ok, error) => reason = ok ? null : error;
        var lobby = (Lobby)FormatterServices.GetUninitializedObject(typeof(Lobby));
        var host = new OnlinePlayer(null);
        var request = new RPCEvent { eventId = 39, handler = new RPCManager.RPCDefinition { summary = "enum request" } };
        lobby.joiningEvent = request.Then(lobby.ResolveEnumCompression);
        host.OutgoingEvents.Enqueue(request);
        host.EventAckFromRemote(request.eventId);

        var io = new Serializer(64, true) { IsWriting = true, currPlayer = host };
        var reply = new GenericResult.Fail(request);
        io.writer.Write((byte)reply.eventType);
        reply.CustomSerialize(io);
        io.stream.Position = 0;
        io.IsWriting = false;
        io.IsReading = true;
        var received = OnlineEvent.NewFromType((OnlineEvent.EventTypeId)io.reader.ReadByte());
        received.CustomSerialize(io);
        received.Process();
        Console.WriteLine($"Desktop resource request cleared: {lobby.joiningEvent == null}; join failure: {reason}");
        return lobby.joiningEvent == null && reason == "Unable to get enum list." ? 0 : 1;
    }
}
#else

var manager = new LANMatchmakingManager { maxplayercount = 2 };
var owner = new OnlinePlayer("owner");
var accepted = new OnlinePlayer("accepted");
var pending = new OnlinePlayer("pending");
var next = new OnlinePlayer("next");
OnlineManager.lobby = new Lobby { isOwner = true, participants = { owner } };
OnlineManager.mePlayer = owner;
OnlineManager.players.Add(owner);
MatchmakingManager.instances[MatchmakingManager.MatchMakingDomain.LAN] = manager;

Request(pending);
bool reserved = OnlineManager.players.Contains(pending) && !OnlineManager.lobby.participants.Contains(pending);
OnlineManager.netIO.sent.Clear();
Request(next);
var rejection = OnlineManager.netIO.sent;
bool privateFullReply = rejection.Count == 3 && rejection.All(sent => sent.player == next)
    && rejection[0].packet is CustomPacket
    && rejection[1].packet is ModifyPlayerListPacket roster && roster.members.SequenceEqual(new[] { owner })
    && rejection[2].packet is JoinLobbyPacket { max: 2, count: 2 };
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
Console.WriteLine($"Full lobby reply goes only to the guest and identifies the host: {privateFullReply}");
return privateFullReply && reserved && pendingHoldsSeat && releasedSeatCanBeUsed && acceptedRetryKeepsSeat && acceptedHoldsSeat ? 0 : 1;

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
        private const string LobbyFullPacket = "rm-lan-full-v1";
// source: Online/Matchmaking/LANMatchmakingManager.cs
// method: RejectFullLobby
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
        public static OnlinePlayer mePlayer;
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

    public sealed class CustomPacket { public CustomPacket(string key, byte[] data, ushort length) { } }
    public sealed class ModifyPlayerListPacket
    {
        public enum Operation { Add }
        public readonly OnlinePlayer[] members;
        public ModifyPlayerListPacket(Operation op, OnlinePlayer[] players) => members = players;
    }
    public sealed class JoinLobbyPacket
    {
        public readonly int max, count;
        public JoinLobbyPacket(int max, string name, bool password, string mode, int count, params string[] mods)
        {
            this.max = max;
            this.count = count;
        }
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

#endif
