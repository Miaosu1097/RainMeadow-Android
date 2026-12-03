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
        typeof(AbstractPhysicalObject).GetField("realizedObject").SetValue(apo, spear);
        typeof(UpdatableAndDeletable).GetField("room").SetValue(spear, Bare<Room>());
        typeof(Weapon).GetField("<mode>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(spear, Weapon.Mode.StuckInWall);
        var isUnsafe = typeof(RPCs).GetMethod("IsUnsafeForParry", BindingFlags.NonPublic | BindingFlags.Static);
        if (!(bool)isUnsafe.Invoke(null, new object[]{entity}))
            throw new Exception("Guard accepted the realized wall-stuck spear with no abstract sticks");
    }
}
