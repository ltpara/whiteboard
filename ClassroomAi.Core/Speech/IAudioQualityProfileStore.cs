using System.Collections.Generic;

namespace ClassroomAi.Core.Speech
{
    public interface IAudioQualityProfileStore
    {
        IReadOnlyList<AudioQualityProfile> LoadProfiles();
        void SaveProfile(AudioQualityProfile profile);
    }
}
