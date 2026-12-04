// source: Menu/Menus/LobbySelectMenu.cs
using System;

bool pendingExpired = Run(new LANMatchmakingManager.LANLobbyInfo(), resolved: false, checkTimeout: true);
bool steamKeepsWaiting = Run(new LobbyInfo(), resolved: false, checkTimeout: false);
bool resolvedStaysResolved = Run(new LANMatchmakingManager.LANLobbyInfo(), resolved: true, checkTimeout: false);
Console.WriteLine($"LAN expires: {pendingExpired}, Steam waits: {steamKeepsWaiting}, resolved attempt ignored: {resolvedStaysResolved}");
return pendingExpired && steamKeepsWaiting && resolvedStaysResolved ? 0 : 1;

static bool Run(LobbyInfo lobbyInfo, bool resolved, bool checkTimeout)
{
    MatchmakingManager.currentInstance = new();
    MatchmakingManager.currentDomain = lobbyInfo.domain;
    OnlineManager.currentlyJoiningLobby = lobbyInfo;
    var menu = new LobbySelectMenu(lobbyInfo, resolved);
    menu.Update();
    if (MatchmakingManager.currentInstance.Failures != 0) return false;
    menu.Update();
    menu.Update();
    return MatchmakingManager.currentInstance.Failures == (checkTimeout ? 1 : 0);
}

class Menu
{
    public virtual void Update() { }
}
class LobbyInfo
{
    public virtual MatchmakingManager.MatchMakingDomain domain => MatchmakingManager.MatchMakingDomain.Steam;
}
class LANMatchmakingManager : MatchmakingManager
{
    public class LANLobbyInfo : LobbyInfo
    {
        public override MatchMakingDomain domain => MatchMakingDomain.LAN;
    }
}
partial class LobbySelectMenu : Menu
{
// method: Update
    private readonly Manager manager = new();
    private readonly Button joinButton = new();
    private readonly CardSelector lobbyCardSelector = new();
    private readonly Dialog? joiningDialog = new();
    private int joiningTimeoutCount;
    private readonly bool joinResolved;
    private readonly LobbyInfo lastJoinAttempt;
    private readonly int TimeoutTicks = 2;
    private const int FastTimeoutCount = 1;
    private const string ERROR_Unexpected = "Unexpected";
    private string Translate(string value) => value;
    public LobbySelectMenu(LobbyInfo lobbyInfo, bool resolved)
    {
        lastJoinAttempt = lobbyInfo;
        joinResolved = resolved;
        manager.dialog = joiningDialog;
        MatchmakingManager.currentInstance.onFailure = () => manager.StopSideProcess(joiningDialog);
    }
}
class Manager
{
    public Dialog? dialog;
    public void StopSideProcess(Dialog? process) => dialog = null;
}
class Dialog
{
    public void SetText(string value) { }
}
class Button
{
    public readonly Behavior buttonBehav = new();
}
class Behavior
{
    public bool greyedOut;
}
class CardSelector
{
    public readonly LobbyInfo? SelectedLobby;
}
static class OnlineManager
{
    public static Lobby? lobby;
    public static LobbyInfo? currentlyJoiningLobby;
}
class Lobby
{
    public bool enumsChecked;
    public bool isRequesting;
    public bool isAvailable;
    public int enumSyncAttempts;
    public int joiningAttempts;
    public Event? joiningEvent;
}
class Event
{
    public void Abort() { }
}
class MatchmakingManager
{
    public enum MatchMakingDomain { LAN, Steam }
    public static MatchMakingDomain currentDomain;
    public static MatchmakingManager currentInstance = new();
    public int Failures;
    public Action? onFailure;
    public void JoinLobby(bool success, string reason)
    {
        if (success) return;
        Failures++;
        OnlineManager.currentlyJoiningLobby = null;
        onFailure?.Invoke();
    }
}
static class RainMeadow
{
    public static void Warn(string value) { }
    public static void Error(string value) { }
    public static readonly Options rainMeadowOptions = new();
}
class Options
{
    public readonly BoolOption JoiningExtraInfo = new();
}
class BoolOption
{
    public bool Value;
}
