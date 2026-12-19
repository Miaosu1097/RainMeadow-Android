namespace RainMeadow
{
    /// <summary>
    /// PE：本次游戏运行期间缓存“上一次成功进入别人房间时输入的密码”（仅内存，重启清空）。
    /// </summary>
    internal static class PePasswordMemory
    {
        private static string last = "";
        internal static bool Has => !string.IsNullOrEmpty(last);
        internal static string Last => last;
        internal static void Remember(string? password)
        {
            if (!string.IsNullOrEmpty(password)) last = password;
        }
    }
}
