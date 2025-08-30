using System;
using System.Collections.Generic;

namespace Contracts
{
    public class HitRateCalculated
    {
        public Guid RunId { get; set; }
        public double HitRate { get; set; }
        public List<DailyResult> DailyResults { get; set; } = new();
    }

    public class DailyResult
    {
        public DateTime Date { get; set; }
        public double DailyHitRate { get; set; }
        public int TotalUnits { get; set; }
        public int TotalRackPresentations { get; set; }
        public int OrderCount { get; set; }
        public int WaveCount { get; set; }
    }
}