using System;

namespace 播放器.Core
{
    /// <summary>“打开到指定位置”的结果（书签打开并定位）。</summary>
    public sealed class PlaybackOpenPositionEventArgs : EventArgs
    {
        public PlaybackOpenPositionEventArgs(string path, long positionMs, long lengthMs)
        {
            Path = path ?? string.Empty;
            PositionMs = positionMs;
            LengthMs = lengthMs;
        }

        public string Path { get; }

        public long PositionMs { get; }

        public long LengthMs { get; }
    }
}
