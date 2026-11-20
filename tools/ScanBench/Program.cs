using FreeSpaceManager.Core;

// Заготовка I0. Сканирование и генератор датасета — итерация I1.
Console.WriteLine($"ScanBench {AppInfo.Version}");
Console.WriteLine("Usage: ScanBench <path> | --generate S|L   (not implemented until I1)");
return args.Length == 0 ? 0 : 2;
