```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26340.9482)
AMD Ryzen 9 9950X3D 4.30GHz, 1 CPU, 32 logical and 16 physical cores
.NET SDK 10.0.302
  [Host]     : .NET 10.0.10 (10.0.10, 10.0.1026.32716), X64 RyuJIT x86-64-v4
  Job-KZAPPQ : .NET 10.0.10 (10.0.10, 10.0.1026.32716), X64 RyuJIT x86-64-v4

IterationCount=5  LaunchCount=1  WarmupCount=1  

```
| Method                    | Mean          | Error         | StdDev      | Gen0   | Gen1   | Allocated |
|-------------------------- |--------------:|--------------:|------------:|-------:|-------:|----------:|
| CompileLyricScene         | 8,504.5610 ns | 2,619.0482 ns | 680.1585 ns | 0.4730 | 0.0153 |   24392 B |
| FitHdOntoFourK            |     8.7483 ns |     2.3795 ns |   0.6179 ns | 0.0005 |      - |      24 B |
| UniformFitHdOntoFourK     |   825.3523 ns |   282.4023 ns |  73.3390 ns | 0.1068 | 0.0257 |    5368 B |
| DestinationFourKBgraBytes |     0.3581 ns |     0.1899 ns |   0.0493 ns |      - |      - |         - |
| ProhibitedEightKBgraBytes |     6.9491 ns |     2.5424 ns |   0.6602 ns | 0.0005 |      - |      24 B |
| PlanLyricPaintRuns        | 1,084.5806 ns |   536.8957 ns |  83.0852 ns | 0.0610 |      - |    3088 B |
| AudienceCacheKey          |   178.3440 ns |    48.7446 ns |  12.6588 ns | 0.0095 |      - |     480 B |
