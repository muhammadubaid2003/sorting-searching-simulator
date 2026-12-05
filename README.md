# Sorting and Searching Simulator

A web-based C# project for Analysis of Algorithms.

## Run it

Double-click `run.bat`. It builds the C# code, starts the server and opens
http://localhost:5080/ in your browser. Keep its window open while using the app.

It needs Windows with .NET Framework 4.8. There is nothing else to install.

## How it works

1. Choose a list size (10 to 10,000) and a sorting algorithm. Changing the size
   makes a new list. For a custom size, press **Generate list**.
2. Enter a number to search for, click one in the list, or press **Pick one**.
3. **Start search** animates a linear search of the unsorted list, then shows its
   time complexity and growth rate.
4. **Next: sort the list** sorts it, then shows the sort's time complexity and
   growth rate. The animation shows numbers moving from their old positions to
   their sorted positions. It does not show each step of the algorithm.
5. **Next: search the sorted list** animates a binary search, shows its time
   complexity and growth rate, then compares all the stages.

**Start over** keeps the same list, so you can compare sorting algorithms fairly.

## Files

| File | Purpose |
|---|---|
| `src/Algorithms.cs` | Six sorting algorithms, linear search and binary search |
| `src/Analysis.cs` | List generation, counting, timing, complexity and growth rate |
| `src/Program.cs` | C# web server |
| `src/SelfTest.cs` | Tests |
| `web/` | Page, styles, animation and graphs (display only) |

## How results are measured

- **Search work:** each number checked counts as one check.
- **Sort work:** comparisons + moves. Each array write is one move, so a swap is two.
- **Time:** the median of seven measurements, with no animation or counting.
  Fast operations are repeated in batches to get a usable time. Times vary between runs.
- **Search graphs:** measured average checks when the number is in the list,
  compared with the exact worst case. Lists have eight sizes, up to n.
- **Sort graph:** measured operations on random lists, with your list as the last
  point. Big-O gives the shape of the growth, not the exact count, so the n² or
  n log₂ n curve is scaled to meet the last point.
- **When sorting pays off:** an estimate that counts each check, comparison and
  move as one operation:
  `sort operations ÷ (average linear checks − average binary checks)`,
  rounded down, plus 1.

## Run the tests

Close the app first, then run this in PowerShell from the project folder:

    .\run.bat --test
