using IstanbulDisasterSimulator.Models;

namespace IstanbulDisasterSimulator.Algorithms.Sorting;

public static class MergeSortService
{
    public static List<HelpRequest> SortByUrgencyAndTime(IReadOnlyList<HelpRequest> source)
    {
        var arr = source.ToArray();
        if (arr.Length <= 1) return arr.ToList();
        MergeSort(arr, 0, arr.Length - 1);
        return arr.ToList();
    }

    private static void MergeSort(HelpRequest[] arr, int left, int right)
    {
        if (left >= right) return;
        int mid = left + (right - left) / 2;
        MergeSort(arr, left, mid);
        MergeSort(arr, mid + 1, right);
        Merge(arr, left, mid, right);
    }

    private static void Merge(HelpRequest[] arr, int left, int mid, int right)
    {
        int n1 = mid - left + 1, n2 = right - mid;
        var l = new HelpRequest[n1];
        var r = new HelpRequest[n2];
        Array.Copy(arr, left, l, 0, n1);
        Array.Copy(arr, mid + 1, r, 0, n2);
        int i = 0, j = 0, k = left;
        while (i < n1 && j < n2) arr[k++] = Compare(l[i], r[j]) <= 0 ? l[i++] : r[j++];
        while (i < n1) arr[k++] = l[i++];
        while (j < n2) arr[k++] = r[j++];
    }

    private static int Compare(HelpRequest a, HelpRequest b)
    {
        int u = b.Urgency.CompareTo(a.Urgency);
        return u != 0 ? u : a.CreatedAtUtc.CompareTo(b.CreatedAtUtc);
    }
}
