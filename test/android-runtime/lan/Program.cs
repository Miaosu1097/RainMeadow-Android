using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using RainMeadow;

return args is ["reliable"] ? Reliable() : 2;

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
