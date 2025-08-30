using Calculation.Service.Models;

namespace Calculation.Service.Services
{
    public interface IHitRateCalculationService
    {
        Task<double> CalculateHitRateAsync(
            List<Order> orders, 
            int maxOrdersPerStation, 
            int numberOfStations,
            int waveDurationHours,
            int maxSkusPerRack);

        Task<(double hitRate, List<DayResult> dailyResults)> CalculateHitRateWithDailyDataAsync(
            List<Order> orders, 
            int maxOrdersPerStation, 
            int numberOfStations,
            int waveDurationHours,
            int maxSkusPerRack);
            
        Task<double> CalculatePickToOrderHitRateAsync(
            List<Order> orders, 
            int maxSkusPerRack,
            int waveDurationHours);
    }
}