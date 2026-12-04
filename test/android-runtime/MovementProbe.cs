using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using RainMeadow;
using Stick = AbstractPhysicalObject.AbstractObjectStick;

internal static class MovementProbe
{
    private sealed class ProbeState : OnlineEntity.EntityState
    {
        public Action Apply;
        public override void ReadTo(OnlineEntity entity) => Apply();
    }

    private sealed class ExpectedException : Exception { }

    private static T Bare<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

    private static OnlinePhysicalObject Entity()
    {
        var entity = Bare<OnlinePhysicalObject>();
        var apo = Bare<AbstractPhysicalObject>();
        typeof(OnlinePhysicalObject).GetField("apo").SetValue(entity, apo);
        typeof(AbstractPhysicalObject).GetField("stuckObjects").SetValue(apo, new List<Stick>());
        typeof(OnlineEntity).GetField("lastStates").SetValue(entity, new Dictionary<OnlineResource, OnlineEntity.EntityState>());
        OnlinePhysicalObject.map.Add(apo, entity);
        return entity;
    }

    private static Stick Connect(OnlinePhysicalObject a, OnlinePhysicalObject b)
    {
        var stick = Bare<AbstractPhysicalObject.AbstractSpearStick>();
        typeof(Stick).GetField("A").SetValue(stick, a.apo);
        typeof(Stick).GetField("B").SetValue(stick, b.apo);
        a.apo.stuckObjects.Add(stick);
        b.apo.stuckObjects.Add(stick);
        return stick;
    }

    private static void Read(OnlinePhysicalObject entity, OnlineResource resource, Action action)
    {
        var state = Bare<ProbeState>();
        state.Apply = action;
        entity.ReadState(state, resource);
    }

    private static void Expect(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }

    private static void Main()
    {
        var resource = Bare<RoomSession>();
        int failures = 0;
        Run("detached object", () => {
            var a = Entity();
            var b = Entity();
            var stick = Connect(a, b);
            Read(a, resource, () => {
                Expect(a.beingMoved && b.beingMoved, "existing endpoints must be flagged during read");
                stick.Deactivate();
            });
            Expect(!a.beingMoved && !b.beingMoved, "detached object kept movement permission");
        });
        Run("nested scope", () => {
            var a = Entity();
            var b = Entity();
            Connect(a, b);
            a.beingMoved = true;
            Read(a, resource, () => {
                Read(b, resource, () => Expect(a.beingMoved && b.beingMoved, "nested permission missing"));
                Expect(a.beingMoved && b.beingMoved, "outer permission lost on nested return");
            });
            Expect(a.beingMoved && !b.beingMoved, "original flags were not restored");
        });
        Run("exception", () => {
            var a = Entity();
            var b = Entity();
            Connect(a, b);
            try
            {
                Read(a, resource, () => throw new ExpectedException());
                throw new Exception("expected state exception to propagate");
            }
            catch (ExpectedException) { }
            Expect(!a.beingMoved && !b.beingMoved, "exception left movement permission enabled");
        });
        Run("new connection", () => {
            var a = Entity();
            var b = Entity();
            b.beingMoved = true;
            Read(a, resource, () => Connect(a, b));
            Expect(!a.beingMoved && b.beingMoved, "new endpoint lost pre-existing movement permission");
        });
        if (failures != 0) Environment.Exit(1);

        void Run(string name, Action test)
        {
            try
            {
                test();
                Console.WriteLine("PASS " + name);
            }
            catch (Exception e)
            {
                Console.WriteLine("FAIL " + name + ": " + e);
                failures++;
            }
        }
    }
}
