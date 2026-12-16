```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26340.9482)
AMD Ryzen 9 9950X3D 4.30GHz, 1 CPU, 32 logical and 16 physical cores
.NET SDK 10.0.302
  [Host]     : .NET 10.0.10 (10.0.10, 10.0.1026.32716), X64 RyuJIT x86-64-v4
  Job-KZAPPQ : .NET 10.0.10 (10.0.10, 10.0.1026.32716), X64 RyuJIT x86-64-v4

IterationCount=5  LaunchCount=1  WarmupCount=1  

```
| Method                     | Mean         | Error      | StdDev     | Gen0   | Allocated |
|--------------------------- |-------------:|-----------:|-----------:|-------:|----------:|
| FormatRgbHotPath           |     5.129 ns |   1.226 ns |  0.3184 ns | 0.0008 |      40 B |
| MutateFillAndCompileEditor |   971.325 ns |  70.200 ns | 18.2306 ns | 0.0839 |    4256 B |
| CoalescedFillPreviewFrames | 1,289.418 ns | 178.378 ns | 46.3243 ns | 0.1078 |    5512 B |
