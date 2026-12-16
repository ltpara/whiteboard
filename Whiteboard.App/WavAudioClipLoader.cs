using ClassroomAi.Core.Speech;
using System;
using System.IO;

namespace Whiteboard.App
{
    /// <summary>
    /// Validates and loads standard PCM WAV files into <see cref="AudioClip"/> for offline
    /// pronunciation assessment (e.g. grading student homework recordings).
    /// </summary>
    internal static class WavAudioClipLoader
    {
        private const long MaximumFileBytes = 50L * 1024 * 1024; // 50 MB safety cap

        public static AudioClip LoadFromFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("找不到指定的 WAV 音频文件。", filePath);

            var info = new FileInfo(filePath);
            if (info.Length < 44)
                throw new InvalidDataException("音频文件过短，不是有效的 WAV 文件。");
            if (info.Length > MaximumFileBytes)
                throw new InvalidDataException("音频文件超过 50 MB 上限，请剪短后重试。");

            byte[] bytes = File.ReadAllBytes(filePath);
            return LoadFromBytes(bytes);
        }

        public static AudioClip LoadFromBytes(byte[] waveData)
        {
            if (waveData == null || waveData.Length < 44)
                throw new InvalidDataException("无效的 WAV 音频数据。");
            if (waveData[0] != 'R' || waveData[1] != 'I' || waveData[2] != 'F' || waveData[3] != 'F' ||
                waveData[8] != 'W' || waveData[9] != 'A' || waveData[10] != 'V' || waveData[11] != 'E')
                throw new InvalidDataException("仅支持标准 RIFF/WAVE (.wav) 格式音频。");

            int sampleRate = 0;
            int channels = 0;
            int bitsPerSample = 0;
            int audioFormat = 0;
            int dataBytes = 0;

            int offset = 12;
            while (offset + 8 <= waveData.Length)
            {
                bool isFmt = waveData[offset] == 'f' && waveData[offset + 1] == 'm' &&
                             waveData[offset + 2] == 't' && waveData[offset + 3] == ' ';
                bool isData = waveData[offset] == 'd' && waveData[offset + 1] == 'a' &&
                              waveData[offset + 2] == 't' && waveData[offset + 3] == 'a';
                int chunkSize = waveData[offset + 4] | (waveData[offset + 5] << 8) |
                                (waveData[offset + 6] << 16) | (waveData[offset + 7] << 24);
                int chunkStart = offset + 8;

                if (isFmt && chunkStart + 16 <= waveData.Length)
                {
                    audioFormat = waveData[chunkStart] | (waveData[chunkStart + 1] << 8);
                    channels = waveData[chunkStart + 2] | (waveData[chunkStart + 3] << 8);
                    sampleRate = waveData[chunkStart + 4] | (waveData[chunkStart + 5] << 8) |
                                 (waveData[chunkStart + 6] << 16) | (waveData[chunkStart + 7] << 24);
                    bitsPerSample = waveData[chunkStart + 14] | (waveData[chunkStart + 15] << 8);
                }
                else if (isData)
                {
                    int remaining = waveData.Length - chunkStart;
                    dataBytes = chunkSize > 0 ? Math.Min(chunkSize, remaining) : remaining;
                    break;
                }

                if (chunkSize < 0 || chunkStart + (long)chunkSize > waveData.Length)
                    break;
                offset = chunkStart + chunkSize + (chunkSize & 1);
            }

            if (audioFormat != 1)
                throw new InvalidDataException("仅支持未压缩的 PCM WAV 音频（AudioFormat = 1）。");
            if (sampleRate <= 0 || channels <= 0 || bitsPerSample <= 0 || bitsPerSample % 8 != 0 || dataBytes <= 0)
                throw new InvalidDataException("WAV 音频参数无效或不包含音频数据。");

            int bytesPerSecond = sampleRate * channels * (bitsPerSample / 8);
            TimeSpan duration = bytesPerSecond > 0
                ? TimeSpan.FromSeconds((double)dataBytes / bytesPerSecond)
                : TimeSpan.Zero;

            return new AudioClip(waveData, sampleRate, channels, bitsPerSample, duration);
        }
    }
}
