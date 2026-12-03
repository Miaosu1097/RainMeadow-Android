using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using RainMeadow;

internal static class ParryProbe
{
    private static T Bare<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    private static void Main()
    {
        var entity = Bare<OnlinePhysicalObject>();
        var apo = Bare<AbstractPhysicalObject>();
        var spear = Bare<Spear>();
        typeof(OnlinePhysicalObject).GetField("apo").SetValue(entity, apo);
        typeof(AbstractPhysicalObject).GetField("stuckObjects").SetValue(apo, new List<AbstractPhysicalObject.AbstractObjectStick>());
        var realized = typeof(AbstractPhysicalObject).GetField("realizedObject");
        realized.SetValue(apo, spear);
        var room = typeof(UpdatableAndDeletable).GetField("room");
        room.SetValue(spear, Bare<Room>());
        var mode = typeof(Weapon).GetField("<mode>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance);
        var isUnsafe = typeof(RPCs).GetMethod("IsUnsafeForParry", BindingFlags.NonPublic | BindingFlags.Static);
        int failures = 0;
        CheckMode(Weapon.Mode.StuckInWall, true);
        CheckMode(Weapon.Mode.StuckInCreature, true);
        CheckMode(Weapon.Mode.Thrown, false);
        CheckMode(Weapon.Mode.Free, false);
        room.SetValue(spear, null);
        Check("weapon without a physical room", true);
        realized.SetValue(apo, null);
        Check("unrealized weapon", true);
        if (failures != 0) Environment.Exit(1);

        void CheckMode(Weapon.Mode current, bool expected)
        {
            mode.SetValue(spear, current);
            Check(current.ToString(), expected);
        }

        void Check(string name, bool expected)
        {
            var unsafeResult = (bool)isUnsafe.Invoke(null, new object[]{entity});
            if (unsafeResult != expected)
            {
                Console.WriteLine("FAIL " + name + "; expected unsafe=" + expected + ", got=" + unsafeResult);
                failures++;
            }
            else Console.WriteLine("PASS " + name);
        }
    }
}
