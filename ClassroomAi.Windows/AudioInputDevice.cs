using System;

namespace ClassroomAi.Windows
{
    public sealed class AudioInputDevice
    {
        public int DeviceNumber { get; }
        public string Name { get; }
        public string StableId { get; }

        public AudioInputDevice(int deviceNumber, string name)
            : this(deviceNumber, name, Guid.Empty)
        {
        }

        public AudioInputDevice(int deviceNumber, string name, Guid productGuid)
        {
            DeviceNumber = deviceNumber;
            Name = name ?? string.Empty;
            StableId = productGuid == Guid.Empty
                ? "name:" + Name
                : "product:" + productGuid.ToString("N");
        }

        public override string ToString() => Name;
    }
}
