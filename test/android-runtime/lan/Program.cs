using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using RainMeadow;

return args.Length == 1 ? args[0] switch
{
    "reliable" => Reliable(),
    "heartbeat" => Heartbeat(),
    "discovery" => Discovery(),
    "forget" => Forget(),
    "settings" => TimerSettings(),
    "address" => Address(),
    "canceled" => Canceled(),
    "prejoin" => PendingJoin(false) && PendingJoin(true) ? 0 : 1,
    _ => 2
} : 2;

static int Canceled()
{
    using var guest = new UDPPeerManager();
    using var host = new UDPPeerManager();
    var guestEndpoint = Loopback(guest);
    var hostEndpoint = Loopback(host);
    var traffic = new List<byte>();
    guest.Send(new byte[] { 1 }, hostEndpoint, begin_conversation: true);
    ReadNext(host, traffic);
    if (traffic is not [1]) throw new InvalidOperationException("Host did not receive ordinary join request.");

    // The host has reserved a slot and sends its first reliable join response.
    host.Send(new byte[] { 2 }, guestEndpoint);
    // The client cancels while the ACK and first join response are still unread.
    guest.ForgetAllPeers();
    if (guest.GetRemotePeer(hostEndpoint) != null) throw new InvalidOperationException("Cancel did not remove guest transport.");
    Drain(guest, traffic, false);
    Drain(host);
    bool recreated = guest.GetRemotePeer(hostEndpoint) != null;
    bool hostExpired = false;
    host.OnPeerForgotten += endpoint => hostExpired |= endpoint.Equals(guestEndpoint);
    var watch = Stopwatch.StartNew();
    while (watch.ElapsedMilliseconds < 1000)
    {
        guest.Update();
        host.Update();
        Drain(guest, acceptNew: false);
        Drain(host);
        Thread.Sleep(8);
    }
    Console.WriteLine($"join payloads: {string.Join(",", traffic)}; canceled client peer recreated: {recreated}; host peer expired after 2.5× timeout: {hostExpired}");
    return !recreated && hostExpired ? 0 : 1;
}

static bool PendingJoin(bool expireBeforeReply)
{
    using var guest = new UDPPeerManager();
    using var host = new UDPPeerManager();
    var hostEndpoint = Loopback(host);
    var traffic = new List<byte>();
    guest.Send(new byte[] { 1 }, hostEndpoint, begin_conversation: true);
    ReadNext(host, traffic);
    ReadNext(guest, traffic, false); // ACK of the join request
    host.Send(new byte[] { 2 }, Loopback(guest));
    if (expireBeforeReply)
    {
        if (!guest.socket.Poll(1000000, SelectMode.SelectRead)) return false;
        guest.socket.Receive(new byte[64]); // Lose the first reply.
        var options = RainMeadow.RainMeadow.rainMeadowOptions;
        guest.GetRemotePeer(hostEndpoint)!.TicksSinceLastIncomingPacket = (ulong)options.UdpTimeout.Value;
        guest.Update();
        if (guest.GetRemotePeer(hostEndpoint) != null) return false;

        using var otherHost = new UDPPeerManager();
        otherHost.Send(new byte[] { 9 }, Loopback(guest), begin_conversation: true);
        ReadNext(guest, traffic, false, hostEndpoint);
        if (guest.GetRemotePeer(Loopback(otherHost)) != null) return false;

        host.GetRemotePeer(Loopback(guest))!.OutgoingPacketAcummulator = (ulong)options.UdpHeartbeat.Value;
        host.Update();
    }
    ReadNext(guest, traffic, false, hostEndpoint);
    Console.WriteLine($"pending join after expiry={expireBeforeReply}: {string.Join(",", traffic)}");
    if (traffic is not [1, 2]) return false;

    // A full lobby replied but did not add the guest to its roster.
    ReadNext(host);
    guest.ForgetAllPeers();
    guest.Send(new byte[] { 3 }, hostEndpoint, begin_conversation: true);
    ReadNext(host, traffic);
    Console.WriteLine($"immediate retry delivered: {traffic is [1, 2, 3]}");
    return traffic is [1, 2, 3];
}

static int Address()
{
    foreach (string invalid in new[] { "::1", "[::1]:8720", ":8720", "127.0.0.1:0", "127.0.0.1:65536" })
        if (UDPPeerManager.GetEndPointByName(invalid) != null) return 1;
    return Equals(UDPPeerManager.GetEndPointByName("127.0.0.1"), new IPEndPoint(IPAddress.Loopback, 8720))
        && Equals(UDPPeerManager.GetEndPointByName("127.0.0.1:9001"), new IPEndPoint(IPAddress.Loopback, 9001)) ? 0 : 1;
}

static int TimerSettings()
{
    using var manager = new UDPPeerManager();
    var endpoint = Loopback(manager);
    var peer = manager.GetRemotePeer(endpoint, true)!;
    foreach (int value in new[] { 0, -1 })
    {
        RainMeadow.RainMeadow.rainMeadowOptions.UdpHeartbeat.Value = value;
        RainMeadow.RainMeadow.rainMeadowOptions.UdpTimeout.Value = 400;
        manager.Update();
        RainMeadow.RainMeadow.rainMeadowOptions.UdpTimeout.Value = value;
        manager.Update();
        if (manager.GetRemotePeer(endpoint) != peer) return 1;
    }
    return 0;
}

static int Forget()
{
    using var manager = new UDPPeerManager();
    var endpoint = new IPEndPoint(IPAddress.Loopback, manager.port + 1);
    manager.GetRemotePeer(endpoint, true);
    int calls = 0;
    manager.OnPeerForgotten += removed =>
    {
        if (++calls == 1) manager.ForgetPeer(removed);
    };
    manager.ForgetPeer(endpoint);
    return calls == 1 && manager.GetRemotePeer(endpoint) == null ? 0 : 1;
}

static int Discovery()
{
    using var sender = new UDPPeerManager();
    using var receiver = new UDPPeerManager();
    var endpoint = Loopback(receiver);
    sender.Send(new byte[] { 7 }, endpoint, UDPPeerManager.PacketType.UnreliableBroadcast);
    var payloads = new List<byte>();
    ReadNext(receiver, payloads);
    if (payloads is not [7] || sender.GetRemotePeer(endpoint) != null
        || receiver.GetRemotePeer(Loopback(sender)) != null) return 1;

    var previousSession = receiver.GetRemotePeer(Loopback(sender), true)!;
    previousSession.TicksSinceLastIncomingPacket = 200;
    sender.Send(new byte[] { 8 }, endpoint, UDPPeerManager.PacketType.UnreliableBroadcast);
    ReadNext(receiver, payloads);
    Console.WriteLine($"Previous session age after discovery: {previousSession.TicksSinceLastIncomingPacket} ms");
    return payloads is [7, 8] && previousSession.TicksSinceLastIncomingPacket == 200 ? 0 : 1;
}

static int Reliable()
{
    using var sender = new UDPPeerManager();
    using var receiver = new UDPPeerManager();
    var destination = Loopback(receiver);
    var delivered = new List<byte>();
    sender.Send(new byte[] { 1 }, destination, begin_conversation: true);
    sender.Send(new byte[] { 2 }, destination);

    // Do both application sends before processing any ACK.
    ReadNext(receiver, delivered);
    if (receiver.socket.Poll(50000, SelectMode.SelectRead))
        Drain(receiver, delivered);
    for (int round = 0; round < 8; round++)
    {
        Drain(sender);
        Thread.Sleep(45);
        sender.Update();
        if (receiver.socket.Poll(100000, SelectMode.SelectRead))
            Drain(receiver, delivered);
        if (sender.GetRemotePeer(destination)?.outgoingpacket.Count == 0)
            break;
    }
    Drain(receiver, delivered);
    string order = string.Join(",", delivered);
    Console.WriteLine("reliable application payload order: " + order);
    return order == "1,2" ? 0 : 1;
}

static int Heartbeat()
{
    using var sender = new UDPPeerManager();
    using var receiver = new UDPPeerManager();
    var destination = Loopback(receiver);
    var source = Loopback(sender);
    sender.Send(new byte[] { 1 }, destination, begin_conversation: true);
    ReadNext(receiver);
    ReadNext(sender);
    sender.Update();
    receiver.Update();

    Thread.Sleep(55);
    sender.Update();
    int immediateReplies = 0;
    for (int round = 0; round < 5; round++)
    {
        if (receiver.socket.Poll(8000, SelectMode.SelectRead))
            receiver.Recieve(out _);
        if (sender.socket.Poll(8000, SelectMode.SelectRead))
        {
            immediateReplies++;
            sender.Recieve(out _);
        }
    }

    int received = 0;
    bool bothStayedAlive = true;
    var oneWay = Stopwatch.StartNew();
    while (oneWay.ElapsedMilliseconds < 1000)
    {
        sender.Send(new byte[] { 7 }, destination, UDPPeerManager.PacketType.Unreliable);
        sender.Update();
        if (receiver.socket.Poll(8000, SelectMode.SelectRead))
        {
            var delivered = new List<byte>();
            Drain(receiver, delivered);
            received += delivered.Count;
        }
        receiver.Update();
        Drain(sender);
        bothStayedAlive &= sender.GetRemotePeer(destination) != null && receiver.GetRemotePeer(source) != null;
        Thread.Sleep(8);
    }
    bool absentPeerForgotten = false;
    sender.OnPeerForgotten += endpoint => absentPeerForgotten |= endpoint.Equals(destination);
    Thread.Sleep(450);
    sender.Update();
    Console.WriteLine($"immediate heartbeat replies: {immediateReplies}, directional payloads: {received}, alive throughout: {bothStayedAlive}, absent peer forgotten: {absentPeerForgotten}");
    return immediateReplies == 0 && received > 0 && bothStayedAlive && absentPeerForgotten ? 0 : 1;
}

static IPEndPoint Loopback(UDPPeerManager manager) => new(IPAddress.Loopback, manager.port);

static void ReadNext(UDPPeerManager peer, List<byte>? delivered = null, bool acceptNew = true, IPEndPoint? pendingHost = null)
{
    if (!peer.socket.Poll(1000000, SelectMode.SelectRead))
        throw new InvalidOperationException("Timed out awaiting local datagram.");
    var data = peer.Recieve(out _, acceptNew, pendingHost);
    if (data is [byte value])
        delivered?.Add(value);
}

static void Drain(UDPPeerManager peer, List<byte>? delivered = null, bool acceptNew = true)
{
    for (int packet = 0; packet < 16 && peer.IsPacketAvailable(); packet++)
        ReadNext(peer, delivered, acceptNew);
}
