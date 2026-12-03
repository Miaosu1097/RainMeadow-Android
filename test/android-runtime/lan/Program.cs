using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using RainMeadow;

return args is ["reliable"] ? Reliable() : args is ["heartbeat"] ? Heartbeat() : args is ["discovery"] ? Discovery() : args is ["forget"] ? Forget() : args is ["settings"] ? TimerSettings() : args is ["address"] ? Address() : 2;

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
    return payloads.Count == 1 && payloads[0] == 7 && sender.GetRemotePeer(endpoint) == null
        && receiver.GetRemotePeer(Loopback(sender)) == null ? 0 : 1;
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

static void ReadNext(UDPPeerManager peer, List<byte>? delivered = null)
{
    if (!peer.socket.Poll(1000000, SelectMode.SelectRead))
        throw new InvalidOperationException("Timed out awaiting local datagram.");
    var data = peer.Recieve(out _);
    if (data is [byte value])
        delivered?.Add(value);
}

static void Drain(UDPPeerManager peer, List<byte>? delivered = null)
{
    for (int packet = 0; packet < 16 && peer.IsPacketAvailable(); packet++)
        ReadNext(peer, delivered);
}
