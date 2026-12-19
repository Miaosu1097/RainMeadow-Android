#if MEADOW_STEAM_PROBE
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading;
using UnityEngine;

namespace RainMeadow
{
    /// <summary>主线程泵：AndroidJNI 不能在其他线程调用（会 FORTIFY 崩线程）。</summary>
    internal sealed class JavaSteamPump : MonoBehaviour
    {
        internal static JavaSteamPump Instance;
        private void Awake()
        {
            Instance = this;
            // 后台也继续跑 Update（不然切后台心跳发不出去，Steam 会踢）
            UnityEngine.Application.runInBackground = true;
        }
        private void Update()
        {
            AndroidJavaWebSocketConnection.TickAll();
            // 退出联机大厅后会话仍在，需要继续 pump（处理回调/保持状态）
            try { ManagedSteamGameplay.BrowserSession?.Pump(); } catch { }
            try { SteamBrowserSession.Current?.Pump(); } catch { }
            AndroidOngoingNotice.Tick();
        }
        internal static void RunCoroutine(System.Collections.IEnumerator e)
        {
            if (Instance != null) Instance.StartCoroutine(e);
        }
    }

    /// <summary>
    /// 用 Android 原生 SSLSocket（系统 Conscrypt，支持 TLS1.2/1.3）实现 Steam CM 的 WebSocket(443) 连接，
    /// 再通过反射生成的代理类型注入 SteamKit 的 IConnection。
    /// 背景：Unity 自带 Mono 的 TLS 栈（legacy provider）做不了 TLS1.2（Steam 只接受 TLS1.2+ECDHE-GCM）。
    /// </summary>
    internal static class AndroidJavaSteamConn
    {
        private static readonly BepInEx.Logging.ManualLogSource Log =
            BepInEx.Logging.Logger.CreateLogSource("Rain Meadow Steam");
        private static bool installed;
        private static GameObject pumpGo;

        internal static void Install()
        {
            if (installed) return;
            installed = true;
            try
            {
                if (pumpGo == null)
                {
                    pumpGo = new GameObject("RainMeadowSteamPump");
                    UnityEngine.Object.DontDestroyOnLoad(pumpGo);
                    pumpGo.hideFlags = HideFlags.HideAndDontSave;
                    pumpGo.AddComponent<JavaSteamPump>();
                }
            }
            catch (Exception e) { Log.LogWarning("java-ws: pump create fail " + e.GetType().Name + ": " + e.Message); }
            try
            {
                var cm = typeof(SteamKit2.SteamClient).Assembly.GetType("SteamKit2.Internal.CMClient");
                var mi = cm?.GetMethod("CreateConnection", BindingFlags.Instance | BindingFlags.NonPublic);
                if (mi == null) { Log.LogWarning("java-ws: CreateConnection not found"); return; }
                var prefix = typeof(AndroidJavaSteamConn).GetMethod(nameof(Prefix), BindingFlags.Static | BindingFlags.NonPublic);
                var harmony = new HarmonyLib.Harmony("rainmeadow.steam.javaws");
                harmony.Patch(mi, prefix: new HarmonyLib.HarmonyMethod(prefix));
                Log.LogInfo("java-ws: hook installed");
            }
            catch (Exception e) { Log.LogWarning("java-ws: install fail " + e.GetType().Name + ": " + e.Message); }
        }

        private static bool Prefix(SteamKit2.ProtocolTypes protocol, ref object __result)
        {
            try
            {
                if ((protocol & SteamKit2.ProtocolTypes.WebSocket) == 0) return true;
                __result = SteamConnProxy.Create(new AndroidJavaWebSocketConnection());
                return false;
            }
            catch (Exception e)
            {
                Log.LogWarning("java-ws: prefix fail " + e.GetType().Name + ": " + e.Message);
                return true;
            }
        }
    }

    /// <summary>代理类型与真连接之间的桥（每个代理自带 Target，不能用全局单例——多连接会串）。</summary>
    public static class SteamConnBridge
    {
        public static EndPoint GetCurrentEndPoint(object conn) => (conn as AndroidJavaWebSocketConnection)?.CurrentEndPoint;
        public static SteamKit2.ProtocolTypes GetProtocolTypes(object conn) => SteamKit2.ProtocolTypes.WebSocket;
        public static void AddNetMsg(object conn, object d) { (conn as AndroidJavaWebSocketConnection)?.AddEvent(0, d as Delegate); }
        public static void RemoveNetMsg(object conn, object d) { (conn as AndroidJavaWebSocketConnection)?.RemoveEvent(0, d as Delegate); }
        public static void AddConnected(object conn, object d) { (conn as AndroidJavaWebSocketConnection)?.AddEvent(1, d as Delegate); }
        public static void RemoveConnected(object conn, object d) { (conn as AndroidJavaWebSocketConnection)?.RemoveEvent(1, d as Delegate); }
        public static void AddDisconnected(object conn, object d) { (conn as AndroidJavaWebSocketConnection)?.AddEvent(2, d as Delegate); }
        public static void RemoveDisconnected(object conn, object d) { (conn as AndroidJavaWebSocketConnection)?.RemoveEvent(2, d as Delegate); }
        public static void Connect(object conn, EndPoint ep, int timeout) { (conn as AndroidJavaWebSocketConnection)?.Connect(ep, timeout); }
        public static void Disconnect(object conn, bool userInitiated) { (conn as AndroidJavaWebSocketConnection)?.Disconnect(userInitiated); }
        public static void Send(object conn, byte[] data) { (conn as AndroidJavaWebSocketConnection)?.Send(data); }
        public static IPAddress GetLocalIP(object conn) => (conn as AndroidJavaWebSocketConnection)?.LocalIP ?? IPAddress.Any;
    }

    /// <summary>动态生成一个实现 SteamKit2.IConnection（internal）的类型。</summary>
    internal static class SteamConnProxy
    {
        private static Type generated;
        private static FieldInfo targetField;

        internal static object Create(AndroidJavaWebSocketConnection conn)
        {
            if (generated == null)
            {
                generated = Build();
                targetField = generated.GetField("Target");
            }
            var inst = Activator.CreateInstance(generated);
            targetField.SetValue(inst, conn);
            conn.Sender = inst;
            return inst;
        }

        private static Type Build()
        {
            var asm = typeof(SteamKit2.SteamClient).Assembly;
            var iface = asm.GetType("SteamKit2.IConnection");
            if (iface == null) throw new InvalidOperationException("SteamKit2.IConnection not found");

            var ab = AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("RainMeadow.SkConnProxy"), AssemblyBuilderAccess.Run);
            var mb = ab.DefineDynamicModule("RainMeadow.SkConnProxy");
            var tb = mb.DefineType("RainMeadow.SkConnProxy.JavaConn", TypeAttributes.Public | TypeAttributes.Class);
            tb.AddInterfaceImplementation(iface);
            tb.DefineDefaultConstructor(MethodAttributes.Public);
            var target = tb.DefineField("Target", typeof(object), FieldAttributes.Public);

            var bridge = typeof(SteamConnBridge);
            MethodInfo B(string n) => bridge.GetMethod(n, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new MissingMethodException("bridge: " + n);
            foreach (var m in iface.GetMethods())
            {
                var ps = m.GetParameters();
                var pt = new Type[ps.Length];
                for (int i = 0; i < ps.Length; i++) pt[i] = ps[i].ParameterType;
                var dm = tb.DefineMethod(m.Name,
                    MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.NewSlot | MethodAttributes.HideBySig,
                    m.ReturnType, pt);
                var il = dm.GetILGenerator();
                // 每个方法都先把这个代理的目标连接（Target）压栈，桥方法第一个参数接收它
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, target);
                switch (m.Name)
                {
                    case "get_CurrentEndPoint":
                        il.Emit(OpCodes.Call, B("GetCurrentEndPoint")); il.Emit(OpCodes.Ret); break;
                    case "get_ProtocolTypes":
                        il.Emit(OpCodes.Call, B("GetProtocolTypes")); il.Emit(OpCodes.Ret); break;
                    case "add_NetMsgReceived":
                        il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Call, B("AddNetMsg")); il.Emit(OpCodes.Ret); break;
                    case "remove_NetMsgReceived":
                        il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Call, B("RemoveNetMsg")); il.Emit(OpCodes.Ret); break;
                    case "add_Connected":
                        il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Call, B("AddConnected")); il.Emit(OpCodes.Ret); break;
                    case "remove_Connected":
                        il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Call, B("RemoveConnected")); il.Emit(OpCodes.Ret); break;
                    case "add_Disconnected":
                        il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Call, B("AddDisconnected")); il.Emit(OpCodes.Ret); break;
                    case "remove_Disconnected":
                        il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Call, B("RemoveDisconnected")); il.Emit(OpCodes.Ret); break;
                    case "Connect":
                        il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Ldarg_2); il.Emit(OpCodes.Call, B("Connect")); il.Emit(OpCodes.Ret); break;
                    case "Disconnect":
                        il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Call, B("Disconnect")); il.Emit(OpCodes.Ret); break;
                    case "Send":
                        il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Call, B("Send")); il.Emit(OpCodes.Ret); break;
                    case "GetLocalIP":
                        il.Emit(OpCodes.Call, B("GetLocalIP")); il.Emit(OpCodes.Ret); break;
                    default:
                        if (m.ReturnType == typeof(void)) il.Emit(OpCodes.Ret);
                        else { il.Emit(OpCodes.Ldnull); il.Emit(OpCodes.Ret); }
                        break;
                }
                tb.DefineMethodOverride(dm, m);
            }
            return tb.CreateType();
        }
    }

    internal sealed class AndroidJavaWebSocketConnection
    {
        private enum State { Idle, Connecting, Connected, Closed }

        private readonly BepInEx.Logging.ManualLogSource Log =
            BepInEx.Logging.Logger.CreateLogSource("Rain Meadow Steam");
        private readonly object sendLock = new object();
        private readonly object stateLock = new object();
        private readonly List<byte> rxbuf = new List<byte>();
        private readonly MemoryStream msgBuf = new MemoryStream();
        private readonly Queue<byte[]> outQueue = new Queue<byte[]>();
        private readonly System.Random rnd = new System.Random();
        private static readonly List<AndroidJavaWebSocketConnection> all = new List<AndroidJavaWebSocketConnection>();

        internal object Sender;
        internal EndPoint CurrentEndPoint { get; private set; }
        internal IPAddress LocalIP = IPAddress.Any;

        private Delegate netMsgDel, connectedDel, disconnectedDel;
        private AndroidJavaObject sslSocket, input, output;
        private IntPtr readMid, writeMid;
        private volatile State state = State.Idle;
        private volatile bool wantClose;
        private int disconnectedRaised;
        private static Type netMsgArgsType, discArgsType;
        // PE：异常日志只用类型+消息，避免 IL2CPP2MONO 下 Exception.ToString() 再次抛 BadImageFormatException。
        private static string ErrText(Exception e)
        {
            try { return e.GetType().Name + ": " + e.Message; } catch { return "Exception"; }
        }
        private void Warn(string msg) { try { Log.LogWarning(msg); } catch { } }
        private void Info(string msg) { try { Log.LogInfo(msg); } catch { } }
        internal static void TickAll()
        {
            AndroidJavaWebSocketConnection[] list;
            lock (all) { if (all.Count == 0) return; list = all.ToArray(); }
            foreach (var c in list)
            {
                try { c.Tick(); }
                catch (Exception e) { c.Warn("java-ws: tick fail " + ErrText(e)); }
            }
        }

        internal void AddEvent(int kind, Delegate d)
        {
            if (d == null) return;
            if (kind == 0) netMsgDel = Delegate.Combine(netMsgDel, d);
            else if (kind == 1) connectedDel = Delegate.Combine(connectedDel, d);
            else disconnectedDel = Delegate.Combine(disconnectedDel, d);
        }
        internal void RemoveEvent(int kind, Delegate d)
        {
            if (d == null) return;
            if (kind == 0) netMsgDel = Delegate.Remove(netMsgDel, d);
            else if (kind == 1) connectedDel = Delegate.Remove(connectedDel, d);
            else disconnectedDel = Delegate.Remove(disconnectedDel, d);
        }

        internal void Connect(EndPoint endPoint, int timeout)
        {
            CurrentEndPoint = endPoint;
            state = State.Connecting;
            disconnectedRaised = 0;
            lock (all) { if (!all.Contains(this)) all.Add(this); }
        }

        private void CloseFinally(bool userInitiated, string why)
        {
            lock (stateLock)
            {
                if (state == State.Closed) return;
                state = State.Closed;
            }
            // 千万别在这里直接碰 JNI：Disconnect 可能在 SteamKit 的线程池线程上被调用，
            // 非主线程调用 AndroidJavaObject.Call 会直接让进程崩掉（ReflectionHelper.getMethodID）。
            wantClose = true;
            lock (all) { if (!all.Contains(this)) all.Add(this); }
            if (why != null) Warn("java-ws: " + why);
            try { DisconnectRaise(userInitiated); } catch { }
        }

        private static string Chain(Exception e)
        {
            var s = e.GetType().FullName + ": " + e.Message;
            for (var i = e.InnerException; i != null; i = i.InnerException)
                s += " || " + i.GetType().FullName + ": " + i.Message;
            return s;
        }

        private void Raise(Delegate d, EventArgs args)
        {
            if (d == null) return;
            try { d.DynamicInvoke(Sender, args); }
            catch (Exception e) { Warn("java-ws: raise fail " + ErrText(e)); }
        }

        private void DisconnectRaise(bool userInitiated)
        {
            if (Interlocked.Exchange(ref disconnectedRaised, 1) != 0) return;
            try
            {
                if (discArgsType == null)
                    discArgsType = typeof(SteamKit2.SteamClient).Assembly.GetType("SteamKit2.DisconnectedEventArgs");
                var args = (EventArgs)Activator.CreateInstance(discArgsType,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new object[] { userInitiated }, null);
                Raise(disconnectedDel, args);
            }
            catch (Exception e) { Warn("java-ws: disconnect raise fail " + e.GetType().Name + ": " + e.Message); }
        }

        internal void Disconnect(bool userInitiated)
        {
            Info("java-ws: Disconnect(userInitiated=" + userInitiated + ") state=" + state);
            CloseFinally(userInitiated, null);
        }

        internal void Send(byte[] data)
        {
            if (state != State.Connected) { Warn("java-ws: send DROPPED (state=" + state + ") len=" + data.Length); return; }
            int emsgS = data.Length >= 4 ? BitConverter.ToInt32(data, 0) : -1;
            Info("java-ws: " + DateTime.Now.ToString("HH:mm:ss.fff") + " send " + data.Length + " bytes emsg=" + emsgS);
            lock (sendLock) outQueue.Enqueue(data);
        }

        private void Tick()
        {
            if (state == State.Closed)
            {
                if (wantClose)
                {
                    wantClose = false;
                    try { if (sslSocket != null) sslSocket.Call("close"); } catch { }
                    try { input?.Dispose(); } catch { }
                    try { output?.Dispose(); } catch { }
                    try { sslSocket?.Dispose(); } catch { }
                    input = null; output = null; sslSocket = null; readMid = IntPtr.Zero; writeMid = IntPtr.Zero;
                    lock (all) { all.Remove(this); }
                }
                return;
            }
            if (state == State.Connecting) { DoConnect(); return; }
            if (state != State.Connected) return;
            TickConnected();
        }

        // 主线程执行：建立 TLS + WebSocket 升级（会短暂阻塞，正常 0.3~2s）
        private void DoConnect()
        {
            try
            {
                var dns = CurrentEndPoint as DnsEndPoint;
                string host = dns != null ? dns.Host : CurrentEndPoint.ToString();
                int port = dns != null ? dns.Port : 443;

                var fcls = new AndroidJavaClass("javax.net.ssl.SSLSocketFactory");
                var factory = fcls.CallStatic<AndroidJavaObject>("getDefault");
                // 用无连接 socket + connect(addr, timeout)，否则遇到不通主机默认要卡很长（系统超时）
                sslSocket = factory.Call<AndroidJavaObject>("createSocket");
                using (var jaddr = new AndroidJavaObject("java.net.InetSocketAddress", host, port))
                    sslSocket.Call("connect", jaddr, 3500);
                sslSocket.Call("setSoTimeout", 8000);
                sslSocket.Call("startHandshake");
                try
                {
                    // SteamUser.LogOn 需要 LocalIP（NetHelpers.GetMsgIPAddress(base.Client.LocalIP)，null 会 NRE）
                    var addr = sslSocket.Call<AndroidJavaObject>("getLocalAddress");
                    string s = addr.Call<string>("getHostAddress");
                    if (!string.IsNullOrEmpty(s))
                    {
                        int pct = s.IndexOf('%');
                        if (pct > 0) s = s.Substring(0, pct);
                        LocalIP = IPAddress.Parse(s);
                    }
                }
                catch { LocalIP = IPAddress.Any; }
                input = sslSocket.Call<AndroidJavaObject>("getInputStream");
                output = sslSocket.Call<AndroidJavaObject>("getOutputStream");
                IntPtr inCls = AndroidJNI.GetObjectClass(input.GetRawObject());
                readMid = AndroidJNI.GetMethodID(inCls, "read", "([BII)I");
                IntPtr outCls = AndroidJNI.GetObjectClass(output.GetRawObject());
                writeMid = AndroidJNI.GetMethodID(outCls, "write", "([BII)V");
                if (readMid == IntPtr.Zero || writeMid == IntPtr.Zero) throw new InvalidOperationException("JNI method id missing");

                DoUpgrade(host);
                sslSocket.Call("setSoTimeout", 1);
                try { SteamServerDirectory.LastGoodHost = host; } catch { }
                state = State.Connected;
                Info("java-ws: connected wss://" + host + ":" + port + "/cmsocket/");
                Raise(connectedDel, EventArgs.Empty);
            }
            catch (Exception e)
            {
                CloseFinally(false, "connect fail " + ErrText(e));
            }
        }

        private void TickConnected()
        {
            try
            {
                // 注意：Conscrypt 的 SSLSocket 上 InputStream.available() 实测总是 0，
                // 所以不能靠它判断有无数据。DoConnect 里已把 SO_TIMEOUT 设为 1ms，
                // 这里每帧做一次 1ms 超时的 read：
                //   n > 0            → 读到数据
                //   Java 异常(超时)  → 暂时无数据，清掉异常，连接不受影响
                //   n <= 0 且无异常   → 对端真的关了
                bool closed;
                var chunk = ReadJniChecked(out closed);
                if (closed) { CloseFinally(false, "peer closed"); return; }
                if (chunk != null) rxbuf.AddRange(chunk);
                DrainFrames();
                FlushSend();
            }
            catch (Exception e)
            {
                CloseFinally(false, "tick fail " + ErrText(e));
            }
        }

        private byte[] ReadJniChecked(out bool closed)
        {
            closed = false;
            const int max = 4096;
            IntPtr arr = AndroidJNI.NewSByteArray(max);
            try
            {
                var args = new jvalue[3];
                args[0].l = arr;
                args[1].i = 0;
                args[2].i = max;
                int n = AndroidJNI.CallIntMethod(input.GetRawObject(), readMid, args);
                IntPtr ex = AndroidJNI.ExceptionOccurred();
                if (ex != IntPtr.Zero)
                {
                    AndroidJNI.ExceptionClear();
                    AndroidJNI.DeleteLocalRef(ex);
                    return null; // 超时等异常：没数据，连接仍然有效
                }
                if (n <= 0) { closed = true; return null; }
                sbyte[] sb = AndroidJNI.FromSByteArray(arr);
                var buf = new byte[n];
                for (int i = 0; i < n; i++) buf[i] = (byte)sb[i];
                return buf;
            }
            finally { AndroidJNI.DeleteLocalRef(arr); }
        }

        private void DrainFrames()
        {
            while (true)
            {
                byte[] msg;
                try { msg = TryReadMessage(); }
                catch (Exception e) { CloseFinally(false, "frame fail " + Chain(e)); return; }
                if (msg == null) return;
                if (msg.Length == 0) continue;
                int emsgR = msg.Length >= 4 ? BitConverter.ToInt32(msg, 0) : -1;
                Info("java-ws: " + DateTime.Now.ToString("HH:mm:ss.fff") + " recv " + msg.Length + " bytes emsg=" + emsgR);
                try
                {
                    if (netMsgArgsType == null)
                        netMsgArgsType = typeof(SteamKit2.SteamClient).Assembly.GetType("SteamKit2.NetMsgEventArgs");
                    var args = (EventArgs)Activator.CreateInstance(netMsgArgsType,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                        new object[] { msg, CurrentEndPoint }, null);
                    Raise(netMsgDel, args);
                }
                catch (Exception e) { Warn("java-ws: dispatch fail " + ErrText(e)); }
            }
        }

        private void FlushSend()
        {
            while (true)
            {
                byte[] data = null;
                lock (sendLock) { if (outQueue.Count > 0) data = outQueue.Dequeue(); }
                if (data == null) return;
                SendFrame(data, 0x02);
            }
        }

        #region JNI 读写
        private byte[] ReadJni(int max)
        {
            IntPtr arr = AndroidJNI.NewSByteArray(max);
            try
            {
                var args = new jvalue[3];
                args[0].l = arr;
                args[1].i = 0;
                args[2].i = max;
                int n = AndroidJNI.CallIntMethod(input.GetRawObject(), readMid, args);
                if (n <= 0) return null;
                sbyte[] sb = AndroidJNI.FromSByteArray(arr);
                var buf = new byte[n];
                for (int i = 0; i < n; i++) buf[i] = (byte)sb[i];
                return buf;
            }
            finally { AndroidJNI.DeleteLocalRef(arr); }
        }

        private void WriteJni(byte[] data)
        {
            var sb = new sbyte[data.Length];
            for (int i = 0; i < data.Length; i++) sb[i] = (sbyte)data[i];
            IntPtr arr = AndroidJNI.ToSByteArray(sb);
            try
            {
                var args = new jvalue[3];
                args[0].l = arr;
                args[1].i = 0;
                args[2].i = data.Length;
                AndroidJNI.CallVoidMethod(output.GetRawObject(), writeMid, args);
                try { output.Call("flush"); } catch { }
            }
            finally { AndroidJNI.DeleteLocalRef(arr); }
        }
        #endregion

        private bool FillBlocking()
        {
            var chunk = ReadJni(4096);
            if (chunk == null) return false;
            rxbuf.AddRange(chunk);
            return true;
        }

        private void DoUpgrade(string host)
        {
            string key = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
            string req = "GET /cmsocket/ HTTP/1.1\r\nHost: " + host
                + "\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Key: " + key
                + "\r\nSec-WebSocket-Version: 13\r\n\r\n";
            WriteJni(Encoding.ASCII.GetBytes(req));

            int end;
            while (true)
            {
                end = FindHeaderEnd();
                if (end >= 0) break;
                if (!FillBlocking()) throw new IOException("websocket upgrade: closed");
                if (rxbuf.Count > 8192) throw new IOException("websocket upgrade: too large");
            }
            var headBytes = rxbuf.GetRange(0, end + 4).ToArray();
            rxbuf.RemoveRange(0, end + 4);
            var head = Encoding.ASCII.GetString(headBytes);
            if (!head.Contains(" 101")) throw new IOException("websocket upgrade rejected: " + head.Split('\n')[0].Trim());
        }

        private int FindHeaderEnd()
        {
            for (int i = 0; i + 3 < rxbuf.Count; i++)
                if (rxbuf[i] == 13 && rxbuf[i + 1] == 10 && rxbuf[i + 2] == 13 && rxbuf[i + 3] == 10) return i;
            return -1;
        }

        private bool TryParseFrame(out int opcode, out bool fin, out byte[] payload)
        {
            opcode = 0; fin = false; payload = null;
            int n = rxbuf.Count;
            if (n < 2) return false;
            byte b0 = rxbuf[0], b1 = rxbuf[1];
            bool masked = (b1 & 0x80) != 0;
            long len = b1 & 0x7f;
            int p = 2;
            if (len == 126) { if (n < 4) return false; len = ((long)rxbuf[2] << 8) | rxbuf[3]; p = 4; }
            else if (len == 127) { if (n < 10) return false; len = 0; for (int k = 0; k < 8; k++) len = (len << 8) | rxbuf[2 + k]; p = 10; }
            if (len > 32L * 1024 * 1024) throw new IOException("frame too large");
            byte[] mask = null;
            if (masked)
            {
                if (n < p + 4) return false;
                mask = rxbuf.GetRange(p, 4).ToArray();
                p += 4;
            }
            if (n < p + (int)len) return false;
            var data = rxbuf.GetRange(p, (int)len).ToArray();
            rxbuf.RemoveRange(0, p + (int)len);
            if (mask != null) for (int k = 0; k < data.Length; k++) data[k] = (byte)(data[k] ^ mask[k & 3]);
            opcode = b0 & 0x0f;
            fin = (b0 & 0x80) != 0;
            payload = data;
            return true;
        }

        private byte[] TryReadMessage()
        {
            while (true)
            {
                if (!TryParseFrame(out int opcode, out bool fin, out byte[] payload)) return null;
                if (opcode == 8) throw new IOException("ws close frame");
                if (opcode == 9) { SendFrame(payload, 0x0a); continue; }
                if (opcode == 10) continue;
                if (opcode == 0 || opcode == 1 || opcode == 2)
                {
                    msgBuf.Write(payload, 0, payload.Length);
                    if (fin)
                    {
                        var r = msgBuf.ToArray();
                        msgBuf.SetLength(0);
                        return r;
                    }
                }
            }
        }

        private void SendFrame(byte[] data, int opcode)
        {
            lock (sendLock)
            {
                try
                {
                    int len = data.Length;
                    int hdr = 2 + (len < 126 ? 0 : (len <= 65535 ? 2 : 8)) + 4;
                    var f = new byte[hdr + len];
                    f[0] = (byte)(0x80 | opcode);
                    int p = 2;
                    if (len < 126) f[1] = (byte)(0x80 | len);
                    else if (len <= 65535) { f[1] = 0x80 | 126; f[2] = (byte)(len >> 8); f[3] = (byte)len; p = 4; }
                    else { f[1] = 0x80 | 127; for (int i = 0; i < 8; i++) f[2 + i] = (byte)((long)len >> (8 * (7 - i))); p = 10; }
                    var mask = new byte[4];
                    lock (rnd) rnd.NextBytes(mask);
                    f[p] = mask[0]; f[p + 1] = mask[1]; f[p + 2] = mask[2]; f[p + 3] = mask[3];
                    p += 4;
                    for (int i = 0; i < len; i++) f[p + i] = (byte)(data[i] ^ mask[i & 3]);
                    WriteJni(f);
                }
                catch (Exception e) { Warn("java-ws: send fail " + e.GetType().Name + ": " + e.Message); }
            }
        }
    }
}
#endif
