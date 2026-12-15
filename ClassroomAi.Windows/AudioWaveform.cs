using ClassroomAi.Core.Speech;
using System;
using System.Collections.Generic;
using System.IO;

namespace ClassroomAi.Windows
{
    public static class AudioWaveform
    {
        public static IReadOnlyList<double> GetRmsEnvelope(AudioClip clip, int samplesPerBlock)
        {
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            if (samplesPerBlock < 1) throw new ArgumentOutOfRangeException(nameof(samplesPerBlock));
            if (clip.BitsPerSample != 16)
                throw new NotSupportedException("The playback waveform requires 16-bit PCM audio.");

            byte[] wave = clip.CopyWaveData();
            int dataOffset = FindDataChunk(wave, out int dataLength);
            if (dataOffset < 0 || dataLength < 2)
                throw new InvalidDataException("The audio clip contains no PCM data chunk.");

            int channelCount = Math.Max(1, clip.Channels);
            int samplesPerFrame = channelCount;
            int totalFrames = dataLength / (2 * samplesPerFrame);
            int framesPerBlock = Math.Max(1, samplesPerBlock / samplesPerFrame);
            var levels = new List<double>((totalFrames + framesPerBlock - 1) / framesPerBlock);
            int frameIndex = 0;

            while (frameIndex < totalFrames)
            {
                int framesInBlock = Math.Min(framesPerBlock, totalFrames - frameIndex);
                double sumSquares = 0;
                for (int frameOffset = 0; frameOffset < framesInBlock; frameOffset++)
                {
                    for (int channel = 0; channel < channelCount; channel++)
                    {
                        int sampleIndex = frameIndex + frameOffset;
                        int offset = dataOffset + (sampleIndex * channelCount + channel) * 2;
                        short pcm = unchecked((short)(wave[offset] | (wave[offset + 1] << 8)));
                        double normalized = pcm / 32768.0;
                        sumSquares += normalized * normalized;
                    }
                }

                levels.Add(Math.Sqrt(sumSquares / (framesInBlock * channelCount)));
                frameIndex += framesInBlock;
            }

            return levels.AsReadOnly();
        }

        private static int FindDataChunk(byte[] wave, out int dataLength)
        {
            dataLength = 0;
            if (wave.Length < 12 || !IsChunk(wave, 0, "RIFF") || !IsChunk(wave, 8, "WAVE"))
                return -1;

            int offset = 12;
            while (offset + 8 <= wave.Length)
            {
                int chunkLength = ReadInt32(wave, offset + 4);
                if (chunkLength < 0 || offset + 8L + chunkLength > wave.Length) return -1;
                if (IsChunk(wave, offset, "data"))
                {
                    dataLength = chunkLength;
                    return offset + 8;
                }
                offset += 8 + chunkLength + (chunkLength & 1);
            }

            return -1;
        }

        private static bool IsChunk(byte[] data, int offset, string chunk)
        {
            return offset >= 0 && offset + 4 <= data.Length && data[offset] == chunk[0] &&
                data[offset + 1] == chunk[1] && data[offset + 2] == chunk[2] && data[offset + 3] == chunk[3];
        }

        private static int ReadInt32(byte[] data, int offset)
        {
            return data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);
        }
    }
}
