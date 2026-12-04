using System.Text;

namespace RainMeadow
{
    internal static class LANPlayerName
    {
        internal static string ForDisplay(string? value, string fallback)
        {
            if (value is null || value.Length == 0) return fallback;
            var name = new StringBuilder();
            for (int i = 0; i < value.Length && name.Length < 160; i++)
            {
                char c = value[i];
                if (char.IsControl(c) || c == '\u2028' || c == '\u2029') continue;
                // Stock LAN peers read and write one UTF-16 code unit at a time.
                if (char.IsSurrogate(c))
                {
                    if (char.IsSurrogatePair(value, i)) i++;
                    c = '?';
                }
                name.Append(c);
            }
            string label = name.ToString().Trim();
            return label.Length == 0 ? fallback : label;
        }
    }
}
