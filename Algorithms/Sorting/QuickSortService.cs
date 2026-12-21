using IstanbulDisasterSimulator.Models;

namespace IstanbulDisasterSimulator.Algorithms.Sorting;

public static class QuickSortService
{
    public static List<HospitalOption> SortByDistance(IReadOnlyList<HospitalOption> source)
    {
        var arr = source.ToArray();
        if (arr.Length <= 1) return arr.ToList();
        Sort(arr, 0, arr.Length - 1);
        return arr.ToList();
    }

    private static void Sort(HospitalOption[] arr, int low, int high)
    {
        if (low >= high) return;
        int p = Partition(arr, low, high);
        Sort(arr, low, p - 1);
        Sort(arr, p + 1, high);
    }

    private static int Partition(HospitalOption[] arr, int low, int high)
    {
        double pivot = arr[high].DistanceKm;
        int i = low - 1;
        for (int j = low; j < high; j++)
        {
            if (arr[j].DistanceKm <= pivot)
            {
                i++;
                (arr[i], arr[j]) = (arr[j], arr[i]);
            }
        }
        (arr[i + 1], arr[high]) = (arr[high], arr[i + 1]);
        return i + 1;
    }
}
