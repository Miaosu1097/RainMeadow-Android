using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;

internal static class DesktopProtocolProbe
{
    private static List<string> NumberedRpcs(ModuleDefinition module)
    {
        var rpcs = new List<string>();
        // SetupRPCs visits declared methods in type and method metadata order on Mono.
        foreach (var type in module.GetTypes().OrderBy(type => type.MetadataToken.RID))
        {
            if (type.HasGenericParameters || type.IsInterface) continue;
            foreach (var method in type.Methods)
            {
                if (method.CustomAttributes.Any(attr => attr.AttributeType.FullName == "RainMeadow.RPCMethodAttribute"))
                    rpcs.Add((method.IsStatic ? "static " : "instance ") + method.FullName);
            }
        }
        return rpcs;
    }

    private static List<string> PacketTypes(ModuleDefinition module)
    {
        var type = module.GetType("RainMeadow.Packet/Type");
        return type.Fields.Where(field => field.IsLiteral)
            .OrderBy(field => Convert.ToInt32(field.Constant))
            .Select(field => field.Constant + " " + field.Name)
            .ToList();
    }

    private static bool Match(string label, List<string> desktop, List<string> android)
    {
        if (desktop.Count == 0 || desktop.Count != android.Count)
        {
            Console.Error.WriteLine($"{label} count: desktop {desktop.Count}, Android {android.Count}");
            return false;
        }
        for (int i = 0; i < desktop.Count; i++)
        {
            if (desktop[i] == android[i]) continue;
            Console.Error.WriteLine($"{label} entry {i + 1}\n  desktop {desktop[i]}\n  Android {android[i]}");
            return false;
        }
        Console.WriteLine($"Matched {desktop.Count} {label}");
        return true;
    }

    private static int Main(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Usage: DesktopProtocolProbe DESKTOP_PLUGIN ANDROID_PLUGIN");
            return 2;
        }
        using var desktop = ModuleDefinition.ReadModule(args[0]);
        using var android = ModuleDefinition.ReadModule(args[1]);
        bool rpcsMatch = Match("numbered RPCs", NumberedRpcs(desktop), NumberedRpcs(android));
        bool packetsMatch = Match("packet types", PacketTypes(desktop), PacketTypes(android));
        return rpcsMatch && packetsMatch ? 0 : 1;
    }
}
