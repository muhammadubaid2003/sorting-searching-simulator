using System;
using System.Linq;

namespace SortSearchSimulator
{
    // Run with: bin\SortSearchSimulator.exe --test
    public static class SelfTest
    {
        private static int passed, failed;

        public static int Run()
        {
            TestSorts();
            TestSearches();
            TestAnalysis();
            Console.WriteLine();
            Console.WriteLine("Passed: " + passed + ", failed: " + failed);
            return failed == 0 ? 0 : 1;
        }

        private static void Check(string name, bool ok)
        {
            if (ok) passed++; else failed++;
            Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name);
        }

        private static void TestSorts()
        {
            Random rng = new Random(42);
            int[][] inputs =
            {
                new int[0],
                new[] { 5 },
                new[] { 2, 1 },
                Enumerable.Range(0, 200).ToArray(),
                Enumerable.Range(0, 200).Reverse().ToArray(),
                Enumerable.Repeat(7, 200).ToArray(),
                new[] { 3, -1, 3, 0, int.MaxValue, int.MinValue, -1 },
                Enumerable.Range(0, 1000).Select(i => rng.Next(50)).ToArray(),
                Enumerable.Range(0, 1000).Select(i => rng.Next()).ToArray()
            };
            string[] names = { "empty", "one item", "two items", "sorted", "reversed",
                               "all equal", "negative and extreme", "many duplicates", "random" };

            foreach (SortKind kind in Enum.GetValues(typeof(SortKind)))
            {
                for (int i = 0; i < inputs.Length; i++)
                {
                    int[] expected = (int[])inputs[i].Clone();
                    Array.Sort(expected);   // used only to check our own sorts
                    int[] actual = (int[])inputs[i].Clone();
                    SortCounter counter = new SortCounter();
                    Sorts.Run(kind, actual, ref counter);
                    Check(kind + " sort: " + names[i], actual.SequenceEqual(expected));
                }
            }

            // These counts are known exactly, so they confirm that the counters are right.
            Check("Selection makes n(n-1)/2 comparisons", Count(SortKind.Selection, inputs[8]).Comparisons == 499500);
            Check("Bubble on sorted list makes n-1 comparisons", Count(SortKind.Bubble, inputs[3]).Comparisons == 199);
            Check("Bubble on reversed list makes n(n-1) moves", Count(SortKind.Bubble, inputs[4]).Moves == 200 * 199);
            Check("Insertion on sorted list makes n-1 comparisons", Count(SortKind.Insertion, inputs[3]).Comparisons == 199);
            Check("Insertion on reversed list makes n(n-1)/2 comparisons", Count(SortKind.Insertion, inputs[4]).Comparisons == 19900);
        }

        private static SortCounter Count(SortKind kind, int[] input)
        {
            int[] copy = (int[])input.Clone();
            SortCounter counter = new SortCounter();
            Sorts.Run(kind, copy, ref counter);
            return counter;
        }

        private static void TestSearches()
        {
            bool allFound = true, missingOk = true, boundsOk = true;
            for (int n = 0; n <= 130; n++)
            {
                int[] list = Enumerable.Range(0, n).Select(i => i * 2).ToArray();
                long most = 0;
                for (int target = -1; target <= 2 * n; target++)
                {
                    int expected = target >= 0 && target % 2 == 0 && target / 2 < n ? target / 2 : -1;
                    SearchCounter linear = new SearchCounter(), binary = new SearchCounter();
                    bool same = Searches.Linear(list, target, ref linear) == expected
                             && Searches.Binary(list, target, ref binary) == expected;
                    if (expected >= 0)
                    {
                        allFound &= same && linear.Checks == expected + 1;
                    }
                    else missingOk &= same && linear.Checks == n;
                    most = Math.Max(most, binary.Checks);
                }
                boundsOk &= most == Analysis.MaxBinaryChecks(n);
            }
            Check("Searches find every number, sizes 0 to 130", allFound);
            Check("Searches report missing numbers", missingOk);
            Check("Binary worst case is floor(log2 n) + 1", boundsOk);
        }

        private static void TestAnalysis()
        {
            foreach (int size in new[] { 10, 11, 100, 1000, 10000 })
            {
                int[] list = Analysis.Generate(size);
                Check("Generate " + size + ": right size, unique, unsorted",
                    list.Length == size && list.Distinct().Count() == size && !Analysis.IsSorted(list));
            }

            int[] data = Analysis.Generate(1000);
            int[] original = (int[])data.Clone();

            SearchResult linear = Analysis.LinearSearch(data, data[411]);
            Check("Linear search records 412 steps", linear.steps.Count == 412 && linear.foundIndex == 411);
            Check("Linear average is (n+1)/2", linear.growth.points[7].measured == 500.5);
            Check("First position is the best case", Analysis.LinearSearch(data, data[0]).caseName == "Best case");
            Check("Missing number is the worst case", Analysis.LinearSearch(data, -5).caseName == "Worst case");

            foreach (AlgorithmInfo info in Analysis.Algorithms)
            {
                SortResult sort = Analysis.Sort(data, info.key);
                GrowthPoint last = sort.growth.points[7];
                Check(info.name + ": sorted, original kept, graph ends at actual count",
                    Analysis.IsSorted(sort.sorted)
                    && data.SequenceEqual(original)
                    && last.measured == sort.comparisons + sort.moves
                    && Math.Abs(last.reference - last.measured) < 1e-6 * last.measured
                    && sort.timeNs > 0);
                double ratio = sort.growth.measuredRatio;
                Check(info.name + ": growth from n/2 to n is x" + ratio.ToString("0.00"),
                    info.quadratic ? ratio > 3.4 && ratio < 4.6 : ratio > 1.9 && ratio < 2.6);
            }

            int[] sorted = (int[])data.Clone();
            Array.Sort(sorted);
            SearchResult binary = Analysis.BinarySearch(sorted, data[411], 9966);
            Check("Binary search finds the same number in 10 checks or fewer",
                sorted[binary.foundIndex] == data[411] && binary.steps.Count <= 10);
            Check("Break-even is calculated", Analysis.BreakEven(1000, 110, 10) == 11
                && Analysis.BreakEven(1000, 5, 5) == 0);

            bool rejected = false;
            try { Analysis.BinarySearch(data, 1, 0); }
            catch (ArgumentException) { rejected = true; }
            Check("Binary search rejects an unsorted list", rejected);
        }
    }
}
