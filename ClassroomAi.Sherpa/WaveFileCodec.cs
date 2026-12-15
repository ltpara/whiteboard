using ClassroomAi.Core.Speech;
using System;
using System.IO;

namespace ClassroomAi.Sherpa
{
    internal static class WaveFileCodec
    {
        public static byte[] ReadMonoPcm16Bytes(AudioClip clip)
        {
            if (clip.Channels != 1 || clip.BitsPerSample != 16)
                throw new InvalidDataException("Only mono 16-bit PCM WAV audio is supported by the offline speech models.");
            byte[] data = clip.CopyWaveData();
            int samplesOffset = FindDataOffset(data, out int samplesLength);
            if (samplesOffset < 0 || samplesLength < 2)
                throw new InvalidDataException("The WAV file is missing audio data.");
            var samples = new byte[samplesLength];
            Buffer.BlockCopy(data, samplesOffset, samples, 0, samplesLength);
            return samples;
        }

        public static float[] ReadMonoPcm16(AudioClip clip)
        {
            if (clip.Channels != 1 || clip.BitsPerSample != 16)
                throw new InvalidDataException("Only mono 16-bit PCM WAV audio is supported by the offline speech models.");

            byte[] data = clip.CopyWaveData();
            int formatOffset = -1;
            int formatLength = 0;
            int samplesOffset = -1;
            int samplesLength = 0;
            int offset = 12;
            while (offset + 8 <= data.Length)
            {
                int chunkLength = ReadInt32(data, offset + 4);
                if (chunkLength < 0 || offset + 8L + chunkLength > data.Length)
                    throw new InvalidDataException("The WAV file contains an invalid chunk length.");
                if (IsChunk(data, offset, "fmt "))
                {
                    formatOffset = offset + 8;
                    formatLength = chunkLength;
                }
                else if (IsChunk(data, offset, "data"))
                {
                    samplesOffset = offset + 8;
                    samplesLength = chunkLength;
                    break;
                }
                offset += 8 + chunkLength + (chunkLength & 1);
            }

            if (data.Length < 12 || !IsChunk(data, 0, "RIFF") || !IsChunk(data, 8, "WAVE") ||
                formatOffset < 0 || formatLength < 16 || samplesOffset < 0 || samplesLength < 2)
                throw new InvalidDataException("The WAV file is missing a valid PCM format or audio data chunk.");

            int encoding = ReadUInt16(data, formatOffset);
            int channels = ReadUInt16(data, formatOffset + 2);
            int sampleRate = ReadInt32(data, formatOffset + 4);
            int bitsPerSample = ReadUInt16(data, formatOffset + 14);
            if (encoding != 1 || channels != 1 || sampleRate != clip.SampleRate || bitsPerSample != 16)
                throw new InvalidDataException("The WAV audio format does not match the declared mono PCM16 clip format.");

            int sampleCount = samplesLength / 2;
            var samples = new float[sampleCount];
            for (int sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
            {
                int sampleOffset = samplesOffset + sampleIndex * 2;
                short pcm = unchecked((short)(data[sampleOffset] | (data[sampleOffset + 1] << 8)));
                samples[sampleIndex] = pcm / 32768.0f;
            }
            return samples;
        }

        private static int FindDataOffset(byte[] data, out int samplesLength)
        {
            samplesLength = 0;
            if (data.Length < 12 || !IsChunk(data, 0, "RIFF") || !IsChunk(data, 8, "WAVE")) return -1;
            int offset = 12;
            while (offset + 8 <= data.Length)
            {
                int chunkLength = ReadInt32(data, offset + 4);
                if (chunkLength < 0 || offset + 8L + chunkLength > data.Length) return -1;
                if (IsChunk(data, offset, "data"))
                {
                    samplesLength = chunkLength;
                    return offset + 8;
                }
                offset += 8 + chunkLength + (chunkLength & 1);
            }
            return -1;
        }

        public static byte[] WriteMonoPcm16(float[] samples, int sampleRate)
        {
            if (samples == null) throw new ArgumentNullException(nameof(samples));
            if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
            int dataLength = checked(samples.Length * 2);
            using (var output = new MemoryStream(44 + dataLength))
            using (var writer = new BinaryWriter(output))
            {
                writer.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
                writer.Write(36 + dataLength);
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
                writer.Write(dataLength);

                foreach (float sample in samples)
                {
                    float clamped = Math.Max(-1.0f, Math.Min(1.0f, sample));
                    int scaled = (int)Math.Round(clamped * (clamped < 0 ? 32768 : 32767));
                    writer.Write((short)Math.Max(short.MinValue, Math.Min(short.MaxValue, scaled)));
                }
                writer.Flush();
                return output.ToArray();
            }
        }

        private static bool IsChunk(byte[] data, int offset, string chunkName)
        {
            if (offset < 0 || offset + 4 > data.Length) return false;
            return data[offset] == chunkName[0] && data[offset + 1] == chunkName[1] &&
                data[offset + 2] == chunkName[2] && data[offset + 3] == chunkName[3];
        }

        private static int ReadInt32(byte[] data, int offset)
        {
            return data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);
        }

        private static int ReadUInt16(byte[] data, int offset)
        {
            return data[offset] | (data[offset + 1] << 8);
        }
    }
}
