using System.Globalization;
using StudioOps.Tests;

// 사용법: dotnet run --project tests/StudioOps.Tests [-- 이름필터]
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("ko-KR");
CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ko-KR");
Console.OutputEncoding = System.Text.Encoding.UTF8;

var filter = args.Length > 0 ? args[0] : null;
return TestRunner.RunAll(typeof(TestRunner).Assembly, filter);
