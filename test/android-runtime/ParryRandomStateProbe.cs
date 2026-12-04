using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using RainMeadow;
using RandomState = UnityEngine.Random.State;

internal static class ParryRandomStateProbe
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private delegate void SerializeField<T>(Serializer serializer, ref T value);

    [RPCMethod]
    public static void StateArgument(RandomState state) { }

    [Serializable]
    private sealed class Sample
    {
        private int value;
        public Sample(int value) { this.value = value; }
        public int Value => value;
    }

    private static SerializeField<T> Resolve<T>()
    {
        var lookup = typeof(Serializer).GetMethod("GetSerializationMethod", BindingFlags.Static | BindingFlags.NonPublic);
        var method = (MethodInfo)lookup.Invoke(null, new object[] { typeof(T), false, true, true });
        return (SerializeField<T>)method.CreateDelegate(typeof(SerializeField<T>));
    }

    private static void Main()
    {
        // Only the log threshold is needed by the real serializer factory.
        var options = (RainMeadowOptions)FormatterServices.GetUninitializedObject(typeof(RainMeadowOptions));
        var level = (Configurable<RainMeadow.RainMeadow.LogLevel>)FormatterServices.GetUninitializedObject(
            typeof(Configurable<RainMeadow.RainMeadow.LogLevel>));
        level.GetType().GetField("_typedValue", PrivateInstance).SetValue(level, RainMeadow.RainMeadow.LogLevel.Info);
        options.CurrentLogLevel = level;
        RainMeadow.RainMeadow.rainMeadowOptions = options;

        var serialize = Resolve<RandomState>();
        var words = new[] { 7, -11, int.MaxValue, int.MinValue };
        object boxed = default(RandomState);
        for (int i = 0; i < words.Length; i++)
            typeof(RandomState).GetField("s" + i, PrivateInstance).SetValue(boxed, words[i]);
        var source = (RandomState)boxed;
        var io = new Serializer(64, true) { IsWriting = true };
        serialize(io, ref source);
        if (io.Position != 16 || !source.Equals(boxed)) throw new InvalidDataException("Random.State write");
        io.stream.Position = 0;
        foreach (var word in words)
            if (io.reader.ReadInt32() != word) throw new InvalidDataException("Random.State wire order");

        io.IsWriting = false;
        io.IsReading = true;
        io.stream.Position = 0;
        RandomState result = default;
        serialize(io, ref result);
        if (!result.Equals(boxed) || io.Position != 16) throw new InvalidDataException("Random.State read");
        Console.WriteLine("PASS Android Random.State: four Int32 fields, exact 16 bytes, round trip");

        RPCManager.RegisterRPCs(typeof(ParryRandomStateProbe));
        var handler = RPCManager.defsByMethod[typeof(ParryRandomStateProbe).GetMethod(nameof(StateArgument))];
        var outbound = new RPCEvent { args = new object[] { source } };
        var wire = new Serializer(64, true) { IsWriting = true };
        handler.serialize(outbound, wire);
        if (wire.Position != 16) throw new InvalidDataException("RPC argument length");
        wire.stream.Position = 0;
        wire.IsWriting = false;
        wire.IsReading = true;
        var inbound = new RPCEvent();
        handler.serialize(inbound, wire);
        if (wire.Position != 16 || inbound.args.Length != 1 || !boxed.Equals(inbound.args[0]))
            throw new InvalidDataException("Registered RPC argument round trip");
        Console.WriteLine("PASS RPCManager registration and argument delegate: Random.State round trip");

        var serializeClass = Resolve<Sample>();
        var target = new Sample(0);
        var original = target;
        io.stream.Position = 0;
        serializeClass(io, ref target);
        if (!ReferenceEquals(original, target) || target.Value != words[0] || io.Position != 4)
            throw new InvalidDataException("Read into existing class instance");
        Console.WriteLine("PASS existing reference instance: field updated in place");
    }
}
