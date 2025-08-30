using System;

namespace Contracts
{
    public record StartRunCommand
    {
        public string DatasetPath { get; init; } = string.Empty;
        public Guid RunId { get; init; }          
        public int MaxOrdersPerStation { get; init; } = 8;
        public int NumberOfStations { get; init; } = 4;
        public int MaxSkusPerRack { get; init; } = 25;
        public int WaveDurationHours { get; set; } = 2;
    }
}