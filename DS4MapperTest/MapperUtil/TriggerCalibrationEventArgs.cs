using System;

namespace DS4MapperTest
{
    // The trigger calibration moved on (Mapper.TriggerCalibrationChanged): the prompt to show, and the result when it finished.
    public sealed class TriggerCalibrationEventArgs : EventArgs
    {
        public string Message { get; }
        public bool Completed { get; }
        public int LeftOffset { get; }
        public int LeftRange { get; }
        public int RightOffset { get; }
        public int RightRange { get; }

        public TriggerCalibrationEventArgs(string message, bool completed, int leftOffset, int leftRange, int rightOffset, int rightRange)
        {
            Message = message;
            Completed = completed;
            LeftOffset = leftOffset;
            LeftRange = leftRange;
            RightOffset = rightOffset;
            RightRange = rightRange;
        }
    }
}
