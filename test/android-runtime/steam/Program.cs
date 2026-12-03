using System.Diagnostics;
using static Matchmaking;

bool ok = true;
foreach (string scenario in new[] { "pending", "joined", "idle", "send", "other", "local", "cm", "reentrant" })
{
    try
    {
        var backend = new ManagedSteamGameplay(scenario);
        bool pass = backend.Check(scenario);
        Console.WriteLine($"{scenario}: {(pass ? "pass" : "fail")}");
        ok &= pass;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"{scenario}: {ex.GetType().Name} ({ex.StackTrace?.Split('\n')[0].Trim()})");
        ok = false;
    }
}
return ok ? 0 : 1;

partial class ManagedSteamGameplay : Base
{
    private bool joined;
    private bool pumping;
    private ulong failedSendPeer;
    private ulong roomId = 99;
    private ulong ownerId = 2;
    private readonly Session Session = new();
    private AndroidSteamTransport? transport = new();
    private Lobby? roster;
    private Stopwatch? connectionDeadline;
    private CancellationTokenSource? roomOperation;
    private bool roomOperationCancelled;
    private string? pendingCampaign;
    private Task? campaignUpdate;
    private int signalsSent;
    private int signalsReceived;
    private readonly byte[] packet = new byte[32];
    private readonly byte[] rendezvous = new byte[32];
    private int joinFailures;
    private int nestedCalls;
    private static readonly OnlinePlayer Host = new(new ManagedPlayerId(2, "host"));
    private static readonly OnlinePlayer Other = new(new ManagedPlayerId(3, "other"));

    internal ManagedSteamGameplay(string scenario)
    {
        joined = scenario != "pending";
        ownerId = scenario == "local" ? 1UL : 2UL;
        OnlineManager.Backend = this;
        OnlineManager.lobby = new GameLobby();
        OnlineManager.instance.manager = new ProcessManager();
        OnlineManager.players = [Host, Other];
        transport!.StateValue = scenario switch
        {
            "idle" or "send" or "other" or "cm" => 0,
            "joined" or "reentrant" => 5,
            _ => 4
        };
        if (scenario == "cm") Session.IsConnected = false;
        if (scenario is "send" or "other")
        {
            transport.SendValue = 3;
            Send(scenario == "send" ? Host : Other, 0, new byte[] { 42 }, 1, false);
        }
        if (scenario == "reentrant")
        {
            Session.Roster = new Lobby([new Member(2)]);
            DuringDisconnect = () =>
            {
                nestedCalls++;
                Pump();
            };
        }
    }

    internal bool Check(string scenario)
    {
        var net = transport!;
        Pump();
        Pump();
        var manager = OnlineManager.instance.manager;
        return scenario switch
        {
            "pending" => joinFailures == 1 && manager.Switches == 0 && net.Disposals == 1 && transport == null,
            "idle" or "other" or "local" => joinFailures == 0 && manager.Switches == 0 && net.Disposals == 0 && transport == net,
            "reentrant" => manager.Switches == 1 && net.Disposals == 1 && transport == null && nestedCalls == 1,
            _ => joinFailures == 0 && manager.Switches == 1 && manager.Dialogs == 1 && net.Disposals == 1 && transport == null
        };
    }

    private void OnLobbyJoinedEvent(bool success, string reason)
    {
        if (!success) joinFailures++;
    }
    private void OnLobbyLeavingEvent() { }
    private Action? DuringDisconnect;
    private void HandleDisconnect(OnlinePlayer player)
    {
        DuringDisconnect?.Invoke();
        OnlineManager.players.Remove(player);
    }
    private void HandleJoin(OnlinePlayer player) { }
    private void OnPlayerListReceivedEvent(OnlinePlayer[] players) { }
    private IEnumerable<OnlinePlayer> playerList => OnlineManager.players;
    private void RecieveChatMessage(OnlinePlayer player, string text) { }
    private Task PublishCampaignAsync(ulong id, string campaign) => Task.CompletedTask;

    public sealed class ManagedPlayerId(ulong id, string name) : PlayerId
    {
        public readonly SteamID steamID = new(id);
    }
}

class Base
{
    public virtual void JoinLobby(bool success, string failReason = "") { }
    public virtual void LeaveLobby() { }
    public virtual OnlinePlayer GetLobbyOwner() => null!;
}

class OnlinePlayer(PlayerId id)
{
    public readonly PlayerId id = id;
    public bool isMe;
}
class PlayerId;
class SteamID(ulong id)
{
    public readonly ulong m_SteamID = id;
    public ulong ConvertToUInt64() => m_SteamID;
}
static class Matchmaking
{
    public class Lobby(List<Member> members)
    {
        public SteamID? OwnerSteamID = new(2);
        public List<Member> Members = members;
    }

    public class Member(ulong id)
    {
        public SteamID SteamID = new(id);
        public string PersonaName = "player";
    }
}

class Session
{
    public bool IsConnected = true;
    public ulong SteamAccountId = 1;
    public Lobby? Roster;
    public readonly Chat Chat = new();
    public readonly Signaling Signaling = new();
    public void LeaveRoom(ulong id) { }
    public void Pump() { }
    public Lobby? CachedRoom(ulong id) => Roster;
}
class Chat
{
    public void SetLobby(ulong id) { }
    public bool TryReceive(out (ulong sender, string text) chat) { chat = default; return false; }
}
class Signaling
{
    public bool Next(out (ulong peer, byte[] data) signal) { signal = default; return false; }
    public void Reset() { }
    public void Send(ulong peer, byte[] data) { }
}
class AndroidSteamTransport
{
    public int StateValue;
    public int SendValue;
    public int Disposals;
    public void Dispose() => Disposals++;
    public void SetPeers(ulong[] peers) { }
    public int Send(ulong peer, int channel, byte[] data, int size, bool reliable) => SendValue;
    public bool ReceiveSignal(ulong peer, byte[] data) => false;
    public int Read(int channel, out ulong peer, byte[] packet) { peer = 0; return 0; }
    public int PopSignal(out ulong peer, byte[] packet) { peer = 0; return 0; }
    public int State(ulong peer) => StateValue;
}
enum EResult { k_EResultNoConnection = 3 }
enum ESteamNetworkingConnectionState
{
    k_ESteamNetworkingConnectionState_Connected = 3,
    k_ESteamNetworkingConnectionState_ClosedByPeer = 4,
    k_ESteamNetworkingConnectionState_ProblemDetectedLocally = 5
}
class OnlineManager
{
    public static ManagedSteamGameplay Backend = null!;
    public static GameLobby? lobby;
    public static readonly OnlineManager instance = new();
    public static readonly Serializer serializer = new();
    public static List<OnlinePlayer> players = new();
    public ProcessManager manager = new();
    public static void LeaveLobby()
    {
        Backend.LeaveLobby();
        players.Clear();
        lobby = null;
    }
}

class GameLobby { public bool isOwner; }
class Serializer
{
    public byte[] buffer = new byte[32];
    public void ReadData(OnlinePlayer player, int size) { }
    public void EndRead() { }
}
static class CustomManager { public static void ReadCustom(OnlinePlayer player, byte[] data) { } }
class ProcessManager
{
    public int Switches;
    public int Dialogs;
    public void RequestMainProcessSwitch(int process) => Switches++;
    public void ShowDialog(Menu.DialogNotify dialog) => Dialogs++;
}
static class RainMeadow
{
    public static void Warn(string reason) { }
    public static class Ext_ProcessID { public const int LobbySelectMenu = 1; }
}
static class Utils { public static string Translate(string reason) => reason; }
namespace Menu
{
    class DialogNotify(string reason, ProcessManager manager, Action callback);
}
