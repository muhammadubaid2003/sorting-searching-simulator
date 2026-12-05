using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace SortSearchSimulator
{
    // Field names are camelCase because they are sent to the web page as JSON.

    public class Complexity
    {
        public string name, best, average, worst, space, note;
    }

    public class AlgorithmInfo : Complexity
    {
        public string key, stable;
        public bool quadratic;   // true: average O(n^2), false: average O(n log n)
    }

    public class GrowthPoint
    {
        public int n;
        public double measured, reference;
    }

    public class Growth
    {
        public string name, formula, unit, measuredLabel, referenceLabel;
        public List<GrowthPoint> points = new List<GrowthPoint>();
        // How much the work grows between about n/2 and n.
        public int fromN, toN;
        public double measuredRatio, referenceRatio;
    }

    public class SearchResult
    {
        public List<int[]> steps;   // each step is [low, checked position, high]
        public int foundIndex;
        public double timeNs;
        public string caseName;
        public Complexity complexity;
        public Growth growth;
        public long breakEven;      // binary search only; 0 = sorting does not pay off
    }

    public class SortResult
    {
        public int[] sorted;
        public long comparisons, moves;
        public double timeNs;
        public Complexity complexity;
        public Growth growth;
    }

    public static class Analysis
    {
        public const int MinSize = 10;
        public const int MaxSize = 10000;
        private const int TimingRuns = 7;

        private static readonly Random Rng = new Random();
        private static int sink;   // uses search results so the JIT cannot remove the timed work

        public static readonly AlgorithmInfo[] Algorithms =
        {
            Info("Bubble", "Bubble Sort", "O(n)", "O(n²)", "O(n²)", "O(1)", "Yes", true,
                "Best case: the list is already sorted, so one pass is enough."),
            Info("Selection", "Selection Sort", "O(n²)", "O(n²)", "O(n²)", "O(1)", "No", true,
                "Always makes n(n−1)/2 comparisons, whatever the starting order."),
            Info("Insertion", "Insertion Sort", "O(n)", "O(n²)", "O(n²)", "O(1)", "Yes", true,
                "Best case: already sorted. Worst case: reverse order."),
            Info("Merge", "Merge Sort", "O(n log n)", "O(n log n)", "O(n log n)", "O(n)", "Yes", false,
                "Splits the list in half, sorts both halves, then merges them."),
            Info("Quick", "Quick Sort", "O(n log n)", "O(n log n)", "O(n²)", "O(log n)", "No", false,
                "Uses the middle element as pivot. Worst case: pivots keep splitting the list very unevenly."),
            Info("Heap", "Heap Sort", "O(n log n)", "O(n log n)", "O(n log n)", "O(1)", "No", false,
                "Builds a max-heap, then repeatedly moves the largest value to the end. Best case assumes distinct values.")
        };

        private static AlgorithmInfo Info(string key, string name, string best, string average, string worst,
            string space, string stable, bool quadratic, string note)
        {
            return new AlgorithmInfo
            {
                key = key, name = name, best = best, average = average, worst = worst,
                space = space, stable = stable, quadratic = quadratic, note = note
            };
        }

        // Unique random numbers between 1 and 10n, in random order.
        public static int[] Generate(int size)
        {
            CheckSize(size);
            HashSet<int> used = new HashSet<int>();
            int[] list = new int[size];
            int count = 0;
            while (count < size)
            {
                int value = Rng.Next(1, size * 10 + 1);
                if (used.Add(value)) list[count++] = value;
            }
            // A random list is almost never in order, but make sure it is unsorted.
            if (IsSorted(list))
            {
                int temp = list[0];
                list[0] = list[size - 1];
                list[size - 1] = temp;
            }
            return list;
        }

        public static SearchResult LinearSearch(int[] list, int target)
        {
            CheckList(list);
            SearchResult result = Search(list, target, false);
            result.complexity = new Complexity
            {
                name = "Linear Search", best = "O(1)", average = "O(n)", worst = "O(n)", space = "O(1)",
                note = "Checks each number in order, so it also works on an unsorted list."
            };
            result.growth = SearchGrowth(list.Length, false);
            return result;
        }

        public static SearchResult BinarySearch(int[] list, int target, long sortOperations)
        {
            CheckList(list);
            if (!IsSorted(list)) throw new ArgumentException("Binary search needs a sorted list.");
            SearchResult result = Search(list, target, true);
            result.complexity = new Complexity
            {
                name = "Binary Search", best = "O(1)", average = "O(log n)", worst = "O(log n)", space = "O(1)",
                note = "Checks the middle number, then discards the half that cannot contain the target."
            };
            result.growth = SearchGrowth(list.Length, true);
            double averageBinary = result.growth.points[result.growth.points.Count - 1].measured;
            result.breakEven = BreakEven(sortOperations, (list.Length + 1) / 2.0, averageBinary);
            return result;
        }

        public static SortResult Sort(int[] list, string algorithm)
        {
            CheckList(list);
            AlgorithmInfo info = null;
            foreach (AlgorithmInfo candidate in Algorithms)
                if (candidate.key == algorithm) info = candidate;
            if (info == null) throw new ArgumentException("Unknown sorting algorithm.");
            SortKind kind = (SortKind)Enum.Parse(typeof(SortKind), info.key);

            int[] sorted = (int[])list.Clone();
            SortCounter counter = new SortCounter();
            Sorts.Run(kind, sorted, ref counter);

            return new SortResult
            {
                sorted = sorted,
                comparisons = counter.Comparisons,
                moves = counter.Moves,
                timeNs = TimeSort(kind, list),
                complexity = info,
                growth = SortGrowth(kind, info, list.Length, counter.Comparisons + counter.Moves)
            };
        }

        // Smallest number of searches for which sort + binary search does less work
        // than linear search. Comparisons, moves and checks each count as one operation.
        public static long BreakEven(long sortOperations, double averageLinear, double averageBinary)
        {
            double saved = averageLinear - averageBinary;
            if (saved <= 0) return 0;
            return (long)Math.Floor(sortOperations / saved) + 1;
        }

        public static bool IsSorted(int[] list)
        {
            for (int i = 1; i < list.Length; i++)
                if (list[i - 1] > list[i]) return false;
            return true;
        }

        private static void CheckSize(int size)
        {
            if (size < MinSize || size > MaxSize)
                throw new ArgumentException("List size must be from " + MinSize + " to " + MaxSize + ".");
        }

        private static void CheckList(int[] list)
        {
            if (list == null) throw new ArgumentException("Generate a list first.");
            CheckSize(list.Length);
        }

        // ---------- Searching ----------

        private static SearchResult Search(int[] list, int target, bool binary)
        {
            SearchRecorder recorder = new SearchRecorder { Steps = new List<int[]>() };
            int found = binary
                ? Searches.Binary(list, target, ref recorder)
                : Searches.Linear(list, target, ref recorder);

            int checks = recorder.Steps.Count;
            int worst = binary ? MaxBinaryChecks(list.Length) : list.Length;
            string caseName = checks == 1 ? "Best case"
                : checks >= worst ? "Worst case"
                : "Between best and worst";

            return new SearchResult
            {
                steps = recorder.Steps,
                foundIndex = found,
                timeNs = TimeSearch(list, target, binary),
                caseName = caseName
            };
        }

        // floor(log2 n) + 1, using whole-number arithmetic to avoid rounding errors.
        public static int MaxBinaryChecks(int n)
        {
            int checks = 0;
            while (n > 0) { checks++; n /= 2; }
            return checks;
        }

        // For each size, search for every number in the list and average the checks.
        private static Growth SearchGrowth(int n, bool binary)
        {
            Growth growth = new Growth
            {
                name = binary ? "Logarithmic" : "Linear",
                formula = binary ? "log₂ n" : "n",
                unit = "checks",
                measuredLabel = "Measured average (number found)",
                referenceLabel = binary ? "Worst case: ⌊log₂ n⌋ + 1" : "Worst case: n"
            };
            foreach (int size in SampleSizes(n))
            {
                int[] sample = new int[size];
                for (int i = 0; i < size; i++) sample[i] = i;
                // Every target is searched once, so list order does not change the average.
                SearchCounter counter = new SearchCounter();
                for (int target = 0; target < size; target++)
                {
                    if (binary) Searches.Binary(sample, target, ref counter);
                    else Searches.Linear(sample, target, ref counter);
                }
                growth.points.Add(new GrowthPoint
                {
                    n = size,
                    measured = counter.Checks / (double)size,
                    reference = binary ? MaxBinaryChecks(size) : size
                });
            }
            SetRatios(growth);
            return growth;
        }

        // One search is too fast to time, so time a batch lasting at least 1 ms.
        private static double TimeSearch(int[] list, int target, bool binary)
        {
            int repeats = 1;
            while (TimeSearchBatch(list, target, binary, repeats) < 1000000 && repeats < (1 << 24))
                repeats *= 2;

            double[] times = new double[TimingRuns];
            for (int run = 0; run < TimingRuns; run++)
                times[run] = TimeSearchBatch(list, target, binary, repeats) / repeats;
            return Median(times);
        }

        private static double TimeSearchBatch(int[] list, int target, bool binary, int repeats)
        {
            NoSearchProbe probe = new NoSearchProbe();
            int total = 0;
            Stopwatch watch = Stopwatch.StartNew();
            if (binary)
                for (int i = 0; i < repeats; i++) total += Searches.Binary(list, target, ref probe);
            else
                for (int i = 0; i < repeats; i++) total += Searches.Linear(list, target, ref probe);
            watch.Stop();
            sink = total;
            return ToNanoseconds(watch);
        }

        // ---------- Sorting ----------

        private static Growth SortGrowth(SortKind kind, AlgorithmInfo info, int n, long actualOperations)
        {
            Growth growth = new Growth
            {
                name = info.quadratic ? "Quadratic" : "Linearithmic",
                formula = info.quadratic ? "n²" : "n log₂ n",
                unit = "operations",
                measuredLabel = "Measured (comparisons + moves)",
                referenceLabel = (info.quadratic ? "n²" : "n log₂ n") + " curve, scaled to match at n = " + n
            };
            // Big-O describes the shape, not the exact count, so scale the curve
            // to meet the measured value at the last point.
            double scale = actualOperations / Shape(info.quadratic, n);
            foreach (int size in SampleSizes(n))
            {
                long operations = actualOperations;   // the last point is the user's own list
                if (size != n)
                {
                    int[] sample = Shuffled(size);
                    SortCounter counter = new SortCounter();
                    Sorts.Run(kind, sample, ref counter);
                    operations = counter.Comparisons + counter.Moves;
                }
                growth.points.Add(new GrowthPoint
                {
                    n = size,
                    measured = operations,
                    reference = scale * Shape(info.quadratic, size)
                });
            }
            SetRatios(growth);
            return growth;
        }

        private static double Shape(bool quadratic, int n)
        {
            return quadratic ? (double)n * n : n * Math.Log(n, 2);
        }

        // Copies are made before the timer starts, so only the sorting is timed.
        // Small lists are sorted in batches because one sort is too fast to time.
        private static double TimeSort(SortKind kind, int[] list)
        {
            int batch = Math.Max(1, 4000 / list.Length);
            NoSortProbe probe = new NoSortProbe();
            int[] warmUp = (int[])list.Clone();
            Sorts.Run(kind, warmUp, ref probe);

            double[] times = new double[TimingRuns];
            for (int run = 0; run < TimingRuns; run++)
            {
                int[][] copies = new int[batch][];
                for (int i = 0; i < batch; i++) copies[i] = (int[])list.Clone();
                Stopwatch watch = Stopwatch.StartNew();
                for (int i = 0; i < batch; i++) Sorts.Run(kind, copies[i], ref probe);
                watch.Stop();
                times[run] = ToNanoseconds(watch) / batch;
            }
            return Median(times);
        }

        private static int[] Shuffled(int size)
        {
            int[] list = new int[size];
            for (int i = 0; i < size; i++) list[i] = i;
            for (int i = size - 1; i > 0; i--)
            {
                int j = Rng.Next(i + 1);
                int temp = list[i];
                list[i] = list[j];
                list[j] = temp;
            }
            return list;
        }

        // ---------- Shared helpers ----------

        // Eight evenly spaced sizes ending at n. The fourth is about n/2.
        private static IEnumerable<int> SampleSizes(int n)
        {
            for (int i = 1; i <= 8; i++) yield return n * i / 8;
        }

        private static void SetRatios(Growth growth)
        {
            GrowthPoint half = growth.points[3];
            GrowthPoint full = growth.points[7];
            growth.fromN = half.n;
            growth.toN = full.n;
            growth.measuredRatio = full.measured / half.measured;
            growth.referenceRatio = full.reference / half.reference;
        }

        private static double ToNanoseconds(Stopwatch watch)
        {
            return watch.ElapsedTicks * 1e9 / Stopwatch.Frequency;
        }

        private static double Median(double[] values)
        {
            Array.Sort(values);
            return values[values.Length / 2];
        }
    }
}
