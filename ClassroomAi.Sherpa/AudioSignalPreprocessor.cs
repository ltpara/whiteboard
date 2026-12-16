using System;
using System.Collections.Generic;
using System.Text;

namespace ClassroomAi.Sherpa
{
    internal static class AudioSignalPreprocessor
    {
        private const float TargetActiveRms = 0.085f;
        private const float MinimumBoostableActiveRms = 0.0003f;
        private const float MaximumLinearGain = 25.0f;
        private const float PeakCeiling = 0.92f;

        /// <summary>
        /// Removes DC offset and applies conservative active-speech RMS normalization with peak limiting,
        /// recovering quiet USB microphones without amplifying pure room silence or introducing clipping.
        /// </summary>
        public static float[] NormalizeForRecognition(float[] samples, int sampleRate)
        {
            if (samples == null || samples.Length == 0) return Array.Empty<float>();
            if (sampleRate <= 0) return (float[])samples.Clone();

            double sum = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float s = samples[i];
                if (!float.IsNaN(s) && !float.IsInfinity(s))
                    sum += s;
            }
            float mean = (float)(sum / samples.Length);

            var conditioned = new float[samples.Length];
            int frameSize = Math.Max(1, sampleRate / 50); // 20 ms frames
            int frameCount = (samples.Length + frameSize - 1) / frameSize;
            var frameRms = new float[frameCount];
            float peak = 0f;

            for (int frame = 0; frame < frameCount; frame++)
            {
                int start = frame * frameSize;
                int end = Math.Min(samples.Length, start + frameSize);
                double sq = 0;
                for (int i = start; i < end; i++)
                {
                    float s = samples[i];
                    if (float.IsNaN(s) || float.IsInfinity(s)) s = 0f;
                    float centered = s - mean;
                    conditioned[i] = centered;
                    float abs = Math.Abs(centered);
                    if (abs > peak) peak = abs;
                    sq += (double)centered * centered;
                }
                frameRms[frame] = (float)Math.Sqrt(sq / Math.Max(1, end - start));
            }

            if (peak < 1e-6f) return conditioned;

            Array.Sort(frameRms);
            // Use the 90th-percentile frame RMS so leading/trailing silence does not under-estimate voice level.
            int activeIndex = Math.Min(frameRms.Length - 1, (int)(frameRms.Length * 0.90));
            float activeRms = frameRms[activeIndex];

            float gain = 1.0f;
            if (activeRms >= MinimumBoostableActiveRms && activeRms < TargetActiveRms)
            {
                float desired = TargetActiveRms / activeRms;
                float peakLimited = PeakCeiling / peak;
                gain = Math.Min(MaximumLinearGain, Math.Min(desired, peakLimited));
                if (gain < 1.0f) gain = 1.0f;
            }

            if (gain > 1.05f)
            {
                for (int i = 0; i < conditioned.Length; i++)
                {
                    float scaled = conditioned[i] * gain;
                    if (scaled > PeakCeiling) scaled = PeakCeiling;
                    else if (scaled < -PeakCeiling) scaled = -PeakCeiling;
                    conditioned[i] = scaled;
                }
            }

            return conditioned;
        }

        public static byte[] FloatToPcm16Bytes(float[] samples)
        {
            if (samples == null || samples.Length == 0) return Array.Empty<byte>();
            var bytes = new byte[samples.Length * 2];
            for (int i = 0; i < samples.Length; i++)
            {
                float s = samples[i];
                if (float.IsNaN(s)) s = 0f;
                float clamped = Math.Max(-1.0f, Math.Min(1.0f, s));
                int value = (int)Math.Round(clamped * 32767.0f);
                if (value > short.MaxValue) value = short.MaxValue;
                else if (value < short.MinValue) value = short.MinValue;
                short pcm = (short)value;
                bytes[i * 2] = (byte)(pcm & 0xFF);
                bytes[i * 2 + 1] = (byte)((pcm >> 8) & 0xFF);
            }
            return bytes;
        }

        /// <summary>
        /// Splits recordings longer than <paramref name="maxChunkSeconds"/> at the quietest window between
        /// <paramref name="minChunkSeconds"/> and <paramref name="maxChunkSeconds"/> to keep offline encoder
        /// models (e.g. SenseVoiceSmall) inside their optimal receptive window.
        /// </summary>
        public static IReadOnlyList<(int Offset, int Length)> SplitLongAudio(
            float[] samples, int sampleRate, double maxChunkSeconds = 24.0, double minChunkSeconds = 12.0)
        {
            var chunks = new List<(int Offset, int Length)>();
            if (samples == null || samples.Length == 0) return chunks;
            int maxSamples = Math.Max(sampleRate, (int)(sampleRate * maxChunkSeconds));
            if (samples.Length <= maxSamples)
            {
                chunks.Add((0, samples.Length));
                return chunks;
            }

            int minSamples = Math.Max(sampleRate, (int)(sampleRate * minChunkSeconds));
            int windowSamples = Math.Max(1, sampleRate / 5); // 200 ms energy window
            int stepSamples = Math.Max(1, sampleRate / 20);  // 50 ms stride

            int start = 0;
            while (start < samples.Length)
            {
                int remaining = samples.Length - start;
                if (remaining <= maxSamples)
                {
                    chunks.Add((start, remaining));
                    break;
                }

                int searchStart = start + minSamples;
                int searchEnd = Math.Min(samples.Length - windowSamples, start + maxSamples);
                int bestSplit = start + maxSamples;
                double lowestEnergy = double.PositiveInfinity;

                for (int pos = searchStart; pos <= searchEnd; pos += stepSamples)
                {
                    double energy = 0;
                    int end = pos + windowSamples;
                    for (int i = pos; i < end; i++)
                    {
                        double v = samples[i];
                        energy += v * v;
                    }
                    if (energy < lowestEnergy)
                    {
                        lowestEnergy = energy;
                        bestSplit = pos + windowSamples / 2;
                    }
                }

                if (bestSplit <= start) bestSplit = start + maxSamples;
                chunks.Add((start, bestSplit - start));
                start = bestSplit;
            }

            return chunks;
        }

        /// <summary>
        /// Removes spurious whitespace between CJK characters/punctuation (common in Vosk Chinese output)
        /// while preserving spaces around Latin words and numbers.
        /// </summary>
        public static string CleanChineseSpacing(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            string trimmed = text.Trim();
            var builder = new StringBuilder(trimmed.Length);
            for (int i = 0; i < trimmed.Length; i++)
            {
                char current = trimmed[i];
                if (char.IsWhiteSpace(current))
                {
                    int next = i + 1;
                    while (next < trimmed.Length && char.IsWhiteSpace(trimmed[next]))
                        next++;
                    if (builder.Length > 0 && next < trimmed.Length)
                    {
                        char prev = builder[builder.Length - 1];
                        char after = trimmed[next];
                        if (IsCjkOrCjkPunctuation(prev) && IsCjkOrCjkPunctuation(after))
                        {
                            i = next - 1;
                            continue;
                        }
                    }
                    builder.Append(' ');
                    i = next - 1;
                }
                else
                {
                    builder.Append(current);
                }
            }
            return builder.ToString().Trim();
        }

        private static bool IsCjkOrCjkPunctuation(char c)
        {
            return (c >= 0x3400 && c <= 0x9FFF) ||
                   (c >= 0xF900 && c <= 0xFAFF) ||
                   (c >= 0x3000 && c <= 0x303F) ||
                   (c >= 0xFF00 && c <= 0xFFEF);
        }
    }
}
