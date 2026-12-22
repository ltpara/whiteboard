using System;
using System.Globalization;
using System.Runtime.Serialization;

namespace TeachingBoard.Host
{
    public enum TeachingModuleMode
    {
        SolidGeometry = 0,
        FunctionGraph = 1,
        AiTutor = 2
    }

    [DataContract]
    public sealed class HostLaunchArgs
    {
        [DataMember(Order = 0)] public string Mode { get; set; } = "solid";
        [DataMember(Order = 1)] public long OwnerHwnd { get; set; }
        [DataMember(Order = 2)] public string Topic { get; set; } = string.Empty;
        [DataMember(Order = 3)] public string ModelsDirectory { get; set; } = string.Empty;
        [DataMember(Order = 4)] public bool ExitRequested { get; set; }

        public TeachingModuleMode ParsedMode
        {
            get
            {
                string m = (Mode ?? string.Empty).Trim().ToLowerInvariant();
                if (m == "function" || m == "func" || m == "graph") return TeachingModuleMode.FunctionGraph;
                if (m == "tutor" || m == "ai" || m == "english") return TeachingModuleMode.AiTutor;
                return TeachingModuleMode.SolidGeometry;
            }
        }

        public static HostLaunchArgs Parse(string[] args)
        {
            var result = new HostLaunchArgs();
            if (args == null) return result;

            for (int i = 0; i < args.Length; i++)
            {
                string a = (args[i] ?? string.Empty).Trim();
                if (string.Equals(a, "--mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    result.Mode = args[++i];
                }
                else if (string.Equals(a, "--owner", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    result.OwnerHwnd = ParseHwnd(args[++i]);
                }
                else if (string.Equals(a, "--topic", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    result.Topic = args[++i];
                }
                else if (string.Equals(a, "--models", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    result.ModelsDirectory = args[++i];
                }
                else if (string.Equals(a, "--exit", StringComparison.OrdinalIgnoreCase))
                {
                    result.ExitRequested = true;
                }
                else if (a.Equals("solid", StringComparison.OrdinalIgnoreCase) ||
                         a.Equals("function", StringComparison.OrdinalIgnoreCase) ||
                         a.Equals("tutor", StringComparison.OrdinalIgnoreCase))
                {
                    result.Mode = a;
                }
            }
            return result;
        }

        private static long ParseHwnd(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return 0;
            raw = raw.Trim();
            if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                if (long.TryParse(raw.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hexVal))
                    return hexVal;
            }
            if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long decVal))
                return decVal;
            return 0;
        }
    }
}
