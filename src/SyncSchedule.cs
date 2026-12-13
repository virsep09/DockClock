using System;

namespace DockClock
{
    // UI thread only. Wall time selects frames; elapsed time governs retries.
    internal sealed class SyncSchedule
    {
        DateTime _lastWall, _nextStill, _coverageEnd;
        double _lastElapsed, _retryAfter;
        bool _sampled, _immediate;
        internal DateTime Boundary { get; private set; }
        internal DateTime UploadAt { get; private set; }
        internal double LeadSeconds { get; private set; }

        internal SyncSchedule(double leadSeconds) { LeadSeconds = leadSeconds; }

        internal bool Observe(DateTime now, double elapsed)
        {
            bool jumped = _sampled && Math.Abs((now - _lastWall).TotalSeconds - (elapsed - _lastElapsed)) >= 2;
            _sampled = true;
            _lastWall = now;
            _lastElapsed = elapsed;
            return jumped;
        }

        internal void Reset(DateTime now)
        {
            _coverageEnd = DateTime.MinValue;
            _nextStill = FloorMinute(now).AddMinutes(1);
            _immediate = true;
            _retryAfter = 0;
            PlanNext(now);
        }

        internal bool HasCoverage(DateTime now) { return now < _coverageEnd; }

        // DateTime.MinValue means a single frame sampled at upload time.
        internal bool TryTake(DateTime now, double elapsed, out DateTime boundary)
        {
            boundary = DateTime.MinValue;
            if (elapsed < _retryAfter) return false;
            if (_immediate)
            {
                _immediate = false;
                _nextStill = FloorMinute(now).AddMinutes(1);
                return true;
            }
            if (now > UploadAt.AddSeconds(5) || now >= Boundary)
                PlanNext(now); // Never replay old windows to catch up.
            if (now >= UploadAt)
            {
                boundary = Boundary;
                SetBoundary(Boundary.AddMinutes(Wedge.WindowMinutes));
                return true;
            }
            if (!HasCoverage(now) && now >= _nextStill)
            {
                _nextStill = FloorMinute(now).AddMinutes(1);
                return true;
            }
            return false;
        }

        internal void CompleteWindow(DateTime boundary, double seconds)
        {
            LeadSeconds = Math.Min(65, Math.Max(8, 0.65 * LeadSeconds + 0.35 * seconds));
            _coverageEnd = boundary.AddMinutes(Wedge.WindowMinutes);
            SetBoundary(_coverageEnd);
        }

        internal void Retry(DateTime now, double elapsed)
        {
            Reset(now);
            _retryAfter = elapsed + 30;
        }

        internal static DateTime FloorMinute(DateTime time)
        {
            return time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMinute));
        }

        void PlanNext(DateTime now)
        {
            DateTime minute = FloorMinute(now.AddSeconds(LeadSeconds + 6));
            SetBoundary(minute.AddMinutes(Wedge.WindowMinutes - minute.Minute % Wedge.WindowMinutes));
        }

        void SetBoundary(DateTime boundary)
        {
            Boundary = boundary;
            UploadAt = boundary.AddSeconds(-LeadSeconds);
        }
    }
}
