using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using RainMeadow;

namespace UnityEngine { }
namespace RainMeadow
{
    public static class RainMeadow
    {
        public class Option { public int Value; }
        public class Options
        {
            public Option UdpTimeout = new() { Value = 400 };
            public Option UdpHeartbeat = new() { Value = 40 };
        }
        public static Options rainMeadowOptions = new();
        public static void Error(object? value) => Console.Error.WriteLine(value);
        public static void Debug(object? value) { }
    }
}
