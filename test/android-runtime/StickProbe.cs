using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using RainMeadow;
using Stick = AbstractPhysicalObject.AbstractObjectStick;

internal static class StickProbe
{
    private static T Bare<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

    private static OnlinePhysicalObject Entity()
    {
        var entity = Bare<OnlinePhysicalObject>();
        var apo = Bare<AbstractPhysicalObject>();
        typeof(OnlinePhysicalObject).GetField("apo").SetValue(entity, apo);
        apo.stuckObjects = new List<Stick>();
        return entity;
    }

    private sealed class Incoming : AbstractObjStickRepr
    {
        public int Created;
        public Stick Replacement;
        public override void MakeStick(AbstractPhysicalObject source)
        {
            if (Replacement != null) source.stuckObjects.Remove(Replacement);
            var stick = Bare<AbstractPhysicalObject.AbstractSpearStick>();
            typeof(Stick).GetField("A").SetValue(stick, source);
            typeof(Stick).GetField("B").SetValue(stick, b.apo);
            source.stuckObjects.Add(stick);
            Created++;
        }
    }

    private static Incoming Connection()
    {
        var incoming = Bare<Incoming>();
        typeof(AbstractObjStickRepr).GetField("_b", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(incoming, Entity());
        return incoming;
    }

    private static void Main()
    {
        var apply = typeof(AbstractPhysicalObjectState).GetMethod("ApplySticks", BindingFlags.Static | BindingFlags.NonPublic);
        var source = Entity();
        var first = Connection();
        apply.Invoke(null, new object[] { source, new List<AbstractObjStickRepr> { first, first } });
        if (first.Created != 1 || source.apo.stuckObjects.Count != 1)
            throw new Exception("Duplicate attachment after applying one snapshot");

        var next = Connection();
        next.Replacement = source.apo.stuckObjects[0];
        var snapshot = new List<AbstractObjStickRepr> { next };
        apply.Invoke(null, new object[] { source, snapshot });
        apply.Invoke(null, new object[] { source, snapshot });
        if (next.Created != 1 || source.apo.stuckObjects.Count != 1 || source.apo.stuckObjects[0].B != next.b.apo)
            throw new Exception("Attachment changed when applying a repeated snapshot");
        Console.WriteLine("PASS duplicate attachment, replacement and repeated snapshot");
    }
}
