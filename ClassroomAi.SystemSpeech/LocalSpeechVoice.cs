using System;

namespace ClassroomAi.SystemSpeech
{
    public sealed class LocalSpeechVoice
    {
        public string Name { get; }
        public string CultureName { get; }
        public string Gender { get; }
        public string Age { get; }

        public LocalSpeechVoice(string name, string cultureName, string gender, string age)
        {
            Name = name ?? string.Empty;
            CultureName = cultureName ?? string.Empty;
            Gender = gender ?? string.Empty;
            Age = age ?? string.Empty;
        }

        public override string ToString()
        {
            return string.IsNullOrWhiteSpace(CultureName) ? Name : Name + " (" + CultureName + ")";
        }
    }
}
