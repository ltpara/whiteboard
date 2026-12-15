using System;

namespace ClassroomAi.Core.Resources
{
    public sealed class ModelResourceException : Exception
    {
        public ModelResourceException(string message) : base(message) { }
        public ModelResourceException(string message, Exception innerException) : base(message, innerException) { }
    }
}
