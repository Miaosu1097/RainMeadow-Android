namespace RainMeadow
{
    /// <summary>
    /// 安卓移植版（PE）自身的构建版本号。
    ///
    /// 规则：每次出包把最后一位 +1（2.0.9 → 2.0.10 → 2.0.11 …），
    /// 除非明确指定整段版本号。该常量与 DLL 绑定，用来区分玩家装的是哪一版。
    /// 房间列表左下角与公告副标题都会显示它。
    /// </summary>
    internal static class AndroidBuildInfo
    {
        /// <summary>当前手机雨甸版本号（源码常量，随 DLL 一起变）。</summary>
        internal const string PeVersion = "2.0.31";

        /// <summary>把 "2.0.10" 这类版本号解析成可比较的整数序列；失败返回 null。</summary>
        internal static int[] Parse(string version)
        {
            if (string.IsNullOrWhiteSpace(version)) return null;
            string[] parts = version.Trim().TrimStart('v', 'V').Split('.');
            var result = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], out int n) || n < 0) return null;
                result[i] = n;
            }
            return result;
        }

        /// <summary>数值比较版本号：a &gt; b 返回正数，相等 0，小于负数。</summary>
        internal static int Compare(string a, string b)
        {
            var left = Parse(a);
            var right = Parse(b);
            if (left == null || right == null) return 0;
            int len = System.Math.Max(left.Length, right.Length);
            for (int i = 0; i < len; i++)
            {
                int l = i < left.Length ? left[i] : 0;
                int r = i < right.Length ? right[i] : 0;
                if (l != r) return l - r;
            }
            return 0;
        }
    }
}
