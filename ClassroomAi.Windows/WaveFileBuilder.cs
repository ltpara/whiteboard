using ClassroomAi.Core.Speech;
using System;
using System.IO;

namespace ClassroomAi.Windows
{
    internal static class WaveFileBuilder
    {
        public static AudioClip CreatePcm16MonoClip(byte[] pcmData, int sampleRate)
        {
            int alignedLength = pcmData.Length & ~1;
            using (var output = new MemoryStream(44 + alignedLength))
            using (var writer = new BinaryWriter(output))
            {
                writer.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
                writer.Write(36 + alignedLength);
                writer.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E' });
                writer.Write(new[] { (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(sampleRate);
                writer.Write(sampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
                writer.Write(alignedLength);
                writer.Write(pcmData, 0, alignedLength);
                writer.Flush();

                TimeSpan duration = TimeSpan.FromSeconds((double)alignedLength / (sampleRate * 2));
                return new AudioClip(output.ToArray(), sampleRate, 1, 16, duration);
            }
        }

        public static void CalculatePcm16Level(byte[] buffer, int length, out double rootMeanSquare, out double peak)
        {
            int sampleCount = length / 2;
            if (sampleCount == 0)
            {
                rootMeanSquare = 0;
                peak = 0;
                return;
            }

            double sumSquares = 0;
            peak = 0;
            for (int index = 0; index < sampleCount; index++)
            {
                int offset = index * 2;
                short pcm = unchecked((short)(buffer[offset] | (buffer[offset + 1] << 8)));
                double sample = pcm / 32768.0;
                double magnitude = Math.Abs(sample);
                sumSquares += sample * sample;
                if (magnitude > peak) peak = magnitude;
            }

            rootMeanSquare = Math.Sqrt(sumSquares / sampleCount);
        }
    }
}
