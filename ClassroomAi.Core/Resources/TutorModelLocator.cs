using System;
using System.IO;

namespace ClassroomAi.Core.Resources
{
    // The preflight check, UI and worker must all select the same GGUF.
    public static class TutorModelLocator
    {
        public const string DefaultModelFile = "gemma-4-E2B-it-Q4_K_M.gguf";

        public static string FindModelFile(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return null;
            string[] candidates;
            try { candidates = Directory.GetFiles(directory, "*.gguf"); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }

            string best = null;
            int bestPriority = int.MaxValue;
            foreach (string path in candidates)
            {
                string name = Path.GetFileName(path).ToLowerInvariant();
                // Projector weights are not language models. Qwen 2.5 was retired.
                if (name.Contains("mmproj") || name.Contains("qwen2.5") || name.Contains("qwen-2.5") ||
                    name.Contains("qwen_2.5") || name.Contains("qwen25-")) continue;
                try
                {
                    if (new FileInfo(path).Length <= 100L * 1024 * 1024) continue;
                }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }

                int priority = GetPriority(name);
                if (priority < bestPriority || (priority == bestPriority &&
                    string.Compare(path, best, StringComparison.OrdinalIgnoreCase) < 0))
                {
                    bestPriority = priority;
                    best = path;
                }
            }
            return best;
        }

        private static int GetPriority(string name)
        {
            if (name.Contains("gemma-4") || name.Contains("gemma4"))
                return name.Contains("4b") ? 2 : name.Contains("2b") ? 3 : 4;
            if (name.Contains("gemma")) return 5;
            if (name.Contains("qwen3.5") || name.Contains("qwen35"))
                return name.Contains("4b") ? 6 : name.Contains("2b") ? 7 : name.Contains("9b") ? 8 : 9;
            if (name.Contains("qwen3"))
                return name.Contains("4b") ? 10 : name.Contains("1.7b") || name.Contains("2b") ? 11 : 12;
            return 50;
        }
    }
}
