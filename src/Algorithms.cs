using System;
using System.Collections.Generic;

namespace SortSearchSimulator
{
    // A "probe" watches an algorithm while it runs.
    //   SortCounter / SearchCounter / SearchRecorder : count or record the steps.
    //   NoSortProbe / NoSearchProbe                  : do nothing, used for timing.
    // Probes are structs, so the JIT compiles a separate version of each algorithm
    // for each probe. The empty calls can be removed, which keeps timing fair.

    public interface ISortProbe
    {
        void Compare();   // two values were compared
        void Move();      // one value was written to an array
    }

    public struct NoSortProbe : ISortProbe
    {
        public void Compare() { }
        public void Move() { }
    }

    public struct SortCounter : ISortProbe
    {
        public long Comparisons;
        public long Moves;
        public void Compare() { Comparisons++; }
        public void Move() { Moves++; }
    }

    public interface ISearchProbe
    {
        // The element at 'index' is checked while low..high is still being searched.
        void Check(int low, int index, int high);
    }

    public struct NoSearchProbe : ISearchProbe
    {
        public void Check(int low, int index, int high) { }
    }

    public struct SearchCounter : ISearchProbe
    {
        public long Checks;
        public void Check(int low, int index, int high) { Checks++; }
    }

    public struct SearchRecorder : ISearchProbe
    {
        public List<int[]> Steps;
        public void Check(int low, int index, int high)
        {
            Steps.Add(new int[] { low, index, high });
        }
    }

    public static class Searches
    {
        // Works on any list. Returns the position, or -1 if not found.
        public static int Linear<T>(int[] a, int target, ref T probe) where T : struct, ISearchProbe
        {
            for (int i = 0; i < a.Length; i++)
            {
                probe.Check(i, i, a.Length - 1);
                if (a[i] == target) return i;
            }
            return -1;
        }

        // Works only on a sorted list. Returns the position, or -1 if not found.
        public static int Binary<T>(int[] a, int target, ref T probe) where T : struct, ISearchProbe
        {
            int low = 0, high = a.Length - 1;
            while (low <= high)
            {
                int mid = low + (high - low) / 2;
                probe.Check(low, mid, high);
                if (a[mid] == target) return mid;
                if (a[mid] < target) low = mid + 1;
                else high = mid - 1;
            }
            return -1;
        }
    }

    public enum SortKind { Bubble, Selection, Insertion, Merge, Quick, Heap }

    public static class Sorts
    {
        public static void Run<T>(SortKind kind, int[] a, ref T probe) where T : struct, ISortProbe
        {
            switch (kind)
            {
                case SortKind.Bubble: Bubble(a, ref probe); break;
                case SortKind.Selection: Selection(a, ref probe); break;
                case SortKind.Insertion: Insertion(a, ref probe); break;
                case SortKind.Merge: Merge(a, ref probe); break;
                case SortKind.Quick: Quick(a, 0, a.Length - 1, ref probe); break;
                case SortKind.Heap: Heap(a, ref probe); break;
                default: throw new ArgumentOutOfRangeException("kind");
            }
        }

        // A swap writes two array elements, so it counts as two moves.
        private static void Swap<T>(int[] a, int i, int j, ref T probe) where T : struct, ISortProbe
        {
            int temp = a[i];
            a[i] = a[j];
            a[j] = temp;
            probe.Move();
            probe.Move();
        }

        private static void Bubble<T>(int[] a, ref T probe) where T : struct, ISortProbe
        {
            for (int end = a.Length - 1; end > 0; end--)
            {
                bool swapped = false;
                for (int i = 0; i < end; i++)
                {
                    probe.Compare();
                    if (a[i] > a[i + 1])
                    {
                        Swap(a, i, i + 1, ref probe);
                        swapped = true;
                    }
                }
                if (!swapped) return;   // already sorted: this gives the O(n) best case
            }
        }

        private static void Selection<T>(int[] a, ref T probe) where T : struct, ISortProbe
        {
            for (int i = 0; i < a.Length - 1; i++)
            {
                int min = i;
                for (int j = i + 1; j < a.Length; j++)
                {
                    probe.Compare();
                    if (a[j] < a[min]) min = j;
                }
                if (min != i) Swap(a, i, min, ref probe);
            }
        }

        private static void Insertion<T>(int[] a, ref T probe) where T : struct, ISortProbe
        {
            for (int i = 1; i < a.Length; i++)
            {
                int value = a[i];
                int j = i - 1;
                while (j >= 0)
                {
                    probe.Compare();
                    if (a[j] <= value) break;
                    a[j + 1] = a[j];
                    probe.Move();
                    j--;
                }
                if (j + 1 != i)
                {
                    a[j + 1] = value;
                    probe.Move();
                }
            }
        }

        private static void Merge<T>(int[] a, ref T probe) where T : struct, ISortProbe
        {
            MergeRange(a, new int[a.Length], 0, a.Length - 1, ref probe);
        }

        private static void MergeRange<T>(int[] a, int[] temp, int low, int high, ref T probe)
            where T : struct, ISortProbe
        {
            if (low >= high) return;
            int mid = low + (high - low) / 2;
            MergeRange(a, temp, low, mid, ref probe);
            MergeRange(a, temp, mid + 1, high, ref probe);

            int left = low, right = mid + 1;
            for (int k = low; k <= high; k++)
            {
                bool takeLeft;
                if (left > mid) takeLeft = false;
                else if (right > high) takeLeft = true;
                else
                {
                    probe.Compare();
                    takeLeft = a[left] <= a[right];   // <= keeps the sort stable
                }
                temp[k] = takeLeft ? a[left++] : a[right++];
                probe.Move();
            }
            for (int k = low; k <= high; k++)
            {
                a[k] = temp[k];
                probe.Move();
            }
        }

        // The pivot is the middle element. Recursing only into the smaller part
        // keeps the call stack at O(log n), even in the O(n^2)-time worst case.
        private static void Quick<T>(int[] a, int low, int high, ref T probe) where T : struct, ISortProbe
        {
            while (low < high)
            {
                int pivot = a[low + (high - low) / 2];
                int i = low, j = high;
                while (i <= j)
                {
                    probe.Compare();
                    while (a[i] < pivot) { i++; probe.Compare(); }
                    probe.Compare();
                    while (a[j] > pivot) { j--; probe.Compare(); }
                    if (i <= j)
                    {
                        if (i != j) Swap(a, i, j, ref probe);
                        i++;
                        j--;
                    }
                }
                if (j - low < high - i)
                {
                    Quick(a, low, j, ref probe);
                    low = i;
                }
                else
                {
                    Quick(a, i, high, ref probe);
                    high = j;
                }
            }
        }

        private static void Heap<T>(int[] a, ref T probe) where T : struct, ISortProbe
        {
            for (int i = a.Length / 2 - 1; i >= 0; i--) SiftDown(a, i, a.Length, ref probe);
            for (int end = a.Length - 1; end > 0; end--)
            {
                Swap(a, 0, end, ref probe);
                SiftDown(a, 0, end, ref probe);
            }
        }

        private static void SiftDown<T>(int[] a, int root, int size, ref T probe) where T : struct, ISortProbe
        {
            while (2 * root + 1 < size)
            {
                int child = 2 * root + 1;
                if (child + 1 < size)
                {
                    probe.Compare();
                    if (a[child + 1] > a[child]) child++;
                }
                probe.Compare();
                if (a[root] >= a[child]) return;
                Swap(a, root, child, ref probe);
                root = child;
            }
        }
    }
}
