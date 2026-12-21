using IstanbulDisasterSimulator.Models;

namespace IstanbulDisasterSimulator.Algorithms.Searching;

public static class BinarySearchService
{
    public static Hospital? SearchHospitalById(IReadOnlyList<Hospital> sortedHospitals, int targetId)
    {
        int low = 0, high = sortedHospitals.Count - 1;
        while (low <= high)
        {
            int mid = low + (high - low) / 2;
            int midId = sortedHospitals[mid].Id;
            if (midId == targetId) return sortedHospitals[mid];
            if (midId < targetId) low = mid + 1;
            else high = mid - 1;
        }
        return null;
    }
}
