using Calculation.Service.Models;

namespace Calculation.Service.Services
{
    public class HitRateCalculationService : IHitRateCalculationService
    {
        private readonly ILogger<HitRateCalculationService> _logger;

        public HitRateCalculationService(ILogger<HitRateCalculationService> logger)
        {
            _logger = logger;
        }

        public async Task<(double hitRate, List<DayResult> dailyResults)> CalculateHitRateWithDailyDataAsync(
            List<Order> orders, 
            int maxOrdersPerStation, 
            int numberOfStations,
            int waveDurationHours,
            int maxSkusPerRack)
        {
            var startTime = DateTime.UtcNow;
            _logger.LogInformation("Starting hit rate calculation with {OrderCount} orders", orders.Count);

            // Group orders by customer and time to create order groups
            var orderGroups = CreateOrderGroups(orders, waveDurationHours);
            _logger.LogInformation("Created {GroupCount} order groups", orderGroups.Count);

            // Group by days for daily hit rate calculation
            var dailyOrderGroups = orderGroups
                .GroupBy(og => og.OrderDateTime.Date)
                .OrderBy(g => g.Key)
                .ToList();

            _logger.LogInformation("Processing {DayCount} days of data", dailyOrderGroups.Count);

            var dailyHitRates = new List<double>();
            var allDayResults = new List<DayResult>();

            for (int dayIndex = 0; dayIndex < dailyOrderGroups.Count; dayIndex++)
            {
                var dayGroup = dailyOrderGroups[dayIndex];
                var dayDate = dayGroup.Key;
                var dayOrders = dayGroup.ToList();

                _logger.LogInformation("Processing day {DayIndex}/{TotalDays}: {Date} with {OrderCount} orders", 
                    dayIndex + 1, dailyOrderGroups.Count, dayDate.ToString("yyyy-MM-dd"), dayOrders.Count);

                // Create waves for this specific day
                var dailyWaves = CreateWaves(dayOrders, waveDurationHours);
                
                if (!dailyWaves.Any())
                {
                    _logger.LogWarning("No waves created for day {Date}, skipping", dayDate.ToString("yyyy-MM-dd"));
                    continue;
                }

                var dayTotalUnits = 0;
                var dayTotalPresentations = 0;
                var dayWaveResults = new List<WaveResult>();

                // Process each wave for this day
                foreach (var wave in dailyWaves)
                {
                    var waveResult = ProcessWave(wave, maxOrdersPerStation, numberOfStations, maxSkusPerRack, dayWaveResults.Count + 1);
                    dayTotalUnits += waveResult.UnitsPickedInWave;
                    dayTotalPresentations += waveResult.RackPresentationsInWave;
                    dayWaveResults.Add(waveResult);
                }

                var dailyHitRate = dayTotalPresentations > 0 ? (double)dayTotalUnits / dayTotalPresentations : 0;
                dailyHitRates.Add(dailyHitRate);

                var dayResult = new DayResult
                {
                    Date = dayDate,
                    DailyHitRate = dailyHitRate,
                    TotalUnits = dayTotalUnits,
                    TotalRackPresentations = dayTotalPresentations,
                    WaveCount = dailyWaves.Count,
                    OrderCount = dayOrders.Count,
                    WaveResults = dayWaveResults
                };

                allDayResults.Add(dayResult);

                _logger.LogInformation("Completed day {Date}: Hit rate {HitRate:F4}, {Units} units, {Presentations} presentations", 
                    dayDate.ToString("yyyy-MM-dd"), dailyHitRate, dayTotalUnits, dayTotalPresentations);

                // Progress logging
                if ((dayIndex + 1) % 30 == 0)
                {
                    _logger.LogInformation("Progress: {Completed}/{Total} days processed ({Percentage:F1}%)", 
                        dayIndex + 1, dailyOrderGroups.Count, (double)(dayIndex + 1) / dailyOrderGroups.Count * 100);
                }
            }

            // Calculate average daily hit rate
            var averageHitRate = dailyHitRates.Count > 0 ? dailyHitRates.Average() : 0;
            var endTime = DateTime.UtcNow;
            
            _logger.LogInformation("Calculation complete. Average daily hit rate: {AvgHitRate:F4} (from {DayCount} days), Duration: {Duration}ms", 
                averageHitRate, dailyHitRates.Count, (endTime - startTime).TotalMilliseconds);
            
            _logger.LogInformation("Daily hit rate range: Min {MinRate:F4}, Max {MaxRate:F4}, StdDev {StdDev:F4}", 
                dailyHitRates.Count > 0 ? dailyHitRates.Min() : 0,
                dailyHitRates.Count > 0 ? dailyHitRates.Max() : 0,
                CalculateStandardDeviation(dailyHitRates));

            return (averageHitRate, allDayResults);
        }

        public async Task<double> CalculateHitRateAsync(
            List<Order> orders, 
            int maxOrdersPerStation, 
            int numberOfStations,
            int waveDurationHours,
            int maxSkusPerRack)
        {
            var (hitRate, _) = await CalculateHitRateWithDailyDataAsync(orders, maxOrdersPerStation, numberOfStations, waveDurationHours, maxSkusPerRack);
            return hitRate;
        }

        private double CalculateStandardDeviation(List<double> values)
        {
            if (values.Count <= 1) return 0;
            
            var average = values.Average();
            var sumOfSquaredDifferences = values.Sum(val => Math.Pow(val - average, 2));
            return Math.Sqrt(sumOfSquaredDifferences / (values.Count - 1));
        }

        public async Task<double> CalculatePickToOrderHitRateAsync(
            List<Order> orders, 
            int maxSkusPerRack,
            int WaveDurationHours)
        {
            // Implementation remains the same for now
            return 0.0;
        }

        private List<OrderGroup> CreateOrderGroups(List<Order> orders, int waveDurationHours)
        {
            // Group by CustomerId and time bucket to create consolidated orders
            // This treats multiple CSV rows from same customer in same time window as one order
            return orders
                .GroupBy(o => new
                {
                    o.CustomerId,
                    TimeBucket = new DateTime(
                        o.GetOrderDateTime().Year,
                        o.GetOrderDateTime().Month,
                        o.GetOrderDateTime().Day,
                        o.GetOrderDateTime().Hour - (o.GetOrderDateTime().Hour % waveDurationHours),
                        0, 0)
                })
                .Select(g => new OrderGroup
                {
                    OrderId = $"{g.Key.CustomerId}_{g.Key.TimeBucket:yyyyMMddHH}",
                    CustomerId = g.Key.CustomerId,
                    OrderDateTime = g.Key.TimeBucket,
                    OrderLines = g.Select(o => new OrderLine
                    {
                        Sku = o.Product,
                        ProductCategory = o.ProductCategory,
                        Quantity = o.Quantity,
                        Sales = o.Sales
                    }).ToList()
                })
                .OrderBy(og => og.OrderDateTime)
                .ToList();
        }

        private List<Wave> CreateWaves(List<OrderGroup> orderGroups, int waveDurationHours)
        {
            var waves = new List<Wave>();
            var currentWave = new Wave();
            
            DateTime? currentWaveStart = null;

            foreach (var orderGroup in orderGroups)
            {
                var waveStartHour = orderGroup.OrderDateTime.Hour - (orderGroup.OrderDateTime.Hour % waveDurationHours);
                var orderWaveStart = new DateTime(
                    orderGroup.OrderDateTime.Year,
                    orderGroup.OrderDateTime.Month,
                    orderGroup.OrderDateTime.Day,
                    waveStartHour,
                    0, 0);

                if (currentWaveStart == null || currentWaveStart != orderWaveStart)
                {
                    if (currentWave.OrderGroups.Any())
                    {
                        waves.Add(currentWave);
                    }
                    
                    currentWave = new Wave
                    {
                        StartTime = orderWaveStart,
                        EndTime = orderWaveStart.AddHours(waveDurationHours)
                    };
                    currentWaveStart = orderWaveStart;
                }

                currentWave.OrderGroups.Add(orderGroup);
            }

            if (currentWave.OrderGroups.Any())
            {
                waves.Add(currentWave);
            }

            return waves;
        }

        private WaveResult ProcessWave(Wave wave, int maxOrdersPerStation, int numberOfStations, int maxSkusPerRack, int waveNumber)
        {
            // Create racks first - this is needed for station assignment
            var racks = CreateRacks(wave, maxSkusPerRack);
            
            // Create stations
            var stations = CreateStations(numberOfStations, maxOrdersPerStation);

            // Assign orders to stations based on SKU commonality
            AssignOrdersToStations(wave.OrderGroups, stations, racks);

            var totalUnits = 0;
            var totalRackPresentations = 0;
            var stationResults = new List<StationResult>();

            // Process each station that has orders
            foreach (var station in stations.Where(s => s.AssignedOrders.Any()))
            {
                var rackPresentations = ProcessStation(station, racks);
                
                var stationUnits = rackPresentations.Sum(rp => rp.UnitsPicked);
                var stationPresentations = rackPresentations.Count;
                
                totalUnits += stationUnits;
                totalRackPresentations += stationPresentations;
                
                var stationResult = new StationResult
                {
                    StationId = station.StationId,
                    RackPresentations = rackPresentations,
                    TotalUnitsPicked = stationUnits,
                    TotalRackPresentations = stationPresentations,
                    StationHitRate = stationPresentations > 0 ? (double)stationUnits / stationPresentations : 0,
                    ProcessedOrders = station.AssignedOrders,
                    ProcessingTime = TimeSpan.FromMilliseconds(100) // Placeholder
                };
                
                stationResults.Add(stationResult);
            }

            return new WaveResult
            {
                WaveNumber = waveNumber,
                StartTime = wave.StartTime,
                EndTime = wave.EndTime,
                UnitsPickedInWave = totalUnits,
                RackPresentationsInWave = totalRackPresentations,
                WaveHitRate = totalRackPresentations > 0 ? (double)totalUnits / totalRackPresentations : 0,
                StationResults = stationResults,
                TotalOrdersInWave = wave.OrderGroups.Count,
                UniqueSkusInWave = wave.OrderGroups.SelectMany(og => og.UniqueSkus).Distinct().ToList()
            };
        }

        private List<Station> CreateStations(int numberOfStations, int maxOrdersPerStation)
        {
            return Enumerable.Range(1, numberOfStations)
                .Select(i => new Station
                {
                    StationId = i,
                    MaxOrders = maxOrdersPerStation
                })
                .ToList();
        }

        private List<Rack> CreateRacks(Wave wave, int maxSkusPerRack)
        {
            var allSkus = wave.OrderGroups
                .SelectMany(og => og.UniqueSkus)
                .Distinct()
                .ToList();

            var racks = new List<Rack>();
            var rackId = 1;

            for (int i = 0; i < allSkus.Count; i += maxSkusPerRack)
            {
                var rackSkus = allSkus.Skip(i).Take(maxSkusPerRack).ToList();
                racks.Add(new Rack
                {
                    RackId = rackId++,
                    Skus = rackSkus,
                    MaxSkus = maxSkusPerRack
                });
            }

            return racks;
        }

        private void AssignOrdersToStations(List<OrderGroup> orderGroups, List<Station> stations, List<Rack> racks)
        {
            // Create a mapping of SKUs to racks for efficient lookup
            var skuToRacks = new Dictionary<string, List<int>>();
            foreach (var rack in racks)
            {
                foreach (var sku in rack.Skus)
                {
                    if (!skuToRacks.ContainsKey(sku))
                        skuToRacks[sku] = new List<int>();
                    skuToRacks[sku].Add(rack.RackId);
                }
            }

            // Group orders by similar SKU requirements to assign to same stations
            var ordersBySkuSimilarity = GroupOrdersBySimilarity(orderGroups, skuToRacks);

            int currentStationIndex = 0;
            foreach (var orderGroup in ordersBySkuSimilarity)
            {
                var targetStation = stations[currentStationIndex % stations.Count];
                
                foreach (var order in orderGroup)
                {
                    // Check if current station can take more orders
                    if (!targetStation.CanTakeOrder)
                    {
                        // Find next available station
                        targetStation = stations.FirstOrDefault(s => s.CanTakeOrder) 
                                     ?? stations.OrderBy(s => s.AssignedOrders.Count).First();
                    }
                    
                    targetStation.AssignedOrders.Add(order);
                }
                
                currentStationIndex++;
            }
        }

        private List<List<OrderGroup>> GroupOrdersBySimilarity(List<OrderGroup> orders, Dictionary<string, List<int>> skuToRacks)
        {
            var result = new List<List<OrderGroup>>();
            var processedOrders = new HashSet<string>();

            foreach (var order in orders)
            {
                if (processedOrders.Contains(order.OrderId))
                    continue;

                var similarOrders = new List<OrderGroup> { order };
                processedOrders.Add(order.OrderId);

                var orderSkus = order.UniqueSkus.ToHashSet();

                // Find orders with similar SKU requirements
                foreach (var otherOrder in orders)
                {
                    if (processedOrders.Contains(otherOrder.OrderId))
                        continue;

                    var otherSkus = otherOrder.UniqueSkus.ToHashSet();
                    var intersection = orderSkus.Intersect(otherSkus).Count();
                    var union = orderSkus.Union(otherSkus).Count();
                    
                    // If there's significant SKU overlap (>30%), group together
                    if (union > 0 && (double)intersection / union > 0.3)
                    {
                        similarOrders.Add(otherOrder);
                        processedOrders.Add(otherOrder.OrderId);
                    }
                }

                result.Add(similarOrders);
            }

            return result;
        }

        private List<RackPresentation> ProcessStation(Station station, List<Rack> racks)
        {
            var rackPresentations = new List<RackPresentation>();
            var remainingOrders = new List<OrderGroup>(station.AssignedOrders);

            while (remainingOrders.Any())
            {
                var requiredSkus = remainingOrders
                    .SelectMany(o => o.UniqueSkus)
                    .Distinct()
                    .ToList();

                // Find the best rack for current requirements
                var bestRack = racks
                    .Where(r => r.Skus.Any(sku => requiredSkus.Contains(sku)))
                    .OrderByDescending(r => r.Skus.Count(sku => requiredSkus.Contains(sku)))
                    .FirstOrDefault();

                if (bestRack == null) 
                {
                    _logger.LogWarning("No suitable rack found for remaining orders at station {StationId}", station.StationId);
                    break;
                }

                var presentation = new RackPresentation
                {
                    RackId = bestRack.RackId,
                    StationId = station.StationId,
                    AvailableSkus = bestRack.Skus,
                    PresentationTime = DateTime.UtcNow
                };

                // Calculate units picked and fulfilled orders
                var fulfilledOrders = new List<OrderGroup>();
                var unitsPicked = 0;

                foreach (var order in remainingOrders.ToList())
                {
                    var orderSkusOnRack = order.UniqueSkus
                        .Where(sku => bestRack.Skus.Contains(sku))
                        .ToList();

                    if (orderSkusOnRack.Any())
                    {
                        var unitsFromThisOrder = order.OrderLines
                            .Where(ol => orderSkusOnRack.Contains(ol.Sku))
                            .Sum(ol => ol.Quantity);

                        unitsPicked += unitsFromThisOrder;

                        // If all SKUs for this order are available on this rack, mark as fulfilled
                        if (order.UniqueSkus.All(sku => bestRack.Skus.Contains(sku)))
                        {
                            fulfilledOrders.Add(order);
                        }
                    }
                }

                presentation.UnitsPicked = unitsPicked;
                presentation.FulfilledOrders = fulfilledOrders;
                presentation.IsCompleted = fulfilledOrders.Any();
                rackPresentations.Add(presentation);

                // Remove fulfilled orders from remaining
                foreach (var fulfilledOrder in fulfilledOrders)
                {
                    remainingOrders.Remove(fulfilledOrder);
                }

                // If no progress was made, break to avoid infinite loop
                if (unitsPicked == 0 && !fulfilledOrders.Any())
                {
                    _logger.LogWarning("No progress made on remaining orders at station {StationId}, breaking loop", station.StationId);
                    break;
                }
            }

            return rackPresentations;
        }
    }
}