using System;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public sealed class PictureSettings
    {
        // Coordinates refer to the original image, before either flip.
        [DataMember(Order = 0)] public double X { get; set; }
        [DataMember(Order = 1)] public double Y { get; set; }
        [DataMember(Order = 2)] public double Width { get; set; } = 1;
        [DataMember(Order = 3)] public double Height { get; set; } = 1;
        [DataMember(Order = 4)] public bool Circle { get; set; }
        [DataMember(Order = 5)] public bool LockAspect { get; set; }
        [DataMember(Order = 6)] public bool FlipX { get; set; }
        [DataMember(Order = 7)] public bool FlipY { get; set; }
        [DataMember(Order = 8)] public double BorderWidth { get; set; }
        [DataMember(Order = 9)] public string BorderColor { get; set; } = "#1466A4";
        [DataMember(Order = 10)] public double CornerRadius { get; set; }
        [DataMember(Order = 11)] public bool Shadow { get; set; }
        [DataMember(Order = 12)] public bool Reflection { get; set; }
        [DataMember(Order = 13, EmitDefaultValue = false)] public string TransparentColor { get; set; }
        [DataMember(Order = 14)] public int Tolerance { get; set; }

        public PictureSettings Clone() => (PictureSettings)MemberwiseClone();

        public void Validate()
        {
            if (!(X >= 0 && Y >= 0 && Width >= .000001 && Height >= .000001 &&
                  X + Width <= 1.00000001 && Y + Height <= 1.00000001))
                throw new InvalidOperationException("图片裁剪范围无效。");
            if (!(BorderWidth >= 0 && BorderWidth <= 24 && CornerRadius >= 0 && CornerRadius <= 200 &&
                  Tolerance >= 0 && Tolerance <= 100) || !ValidRgb(BorderColor) ||
                (TransparentColor != null && !ValidRgb(TransparentColor)))
                throw new InvalidOperationException("图片外观参数无效。");
        }

        private static bool ValidRgb(string value) => value?.Length == 7 && BoardDocument.IsValidColor(value);
    }
}
