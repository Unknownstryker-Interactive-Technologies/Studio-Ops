using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace StudioOps.Tests;

/// <summary>테스트 메서드 표시. 클래스는 public, 메서드는 public static void.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute
{
}

public sealed class AssertionException : Exception
{
    public AssertionException(string message) : base(message)
    {
    }
}

public static class Assert
{
    public static void Equal<T>(T expected, T actual, [CallerArgumentExpression(nameof(actual))] string? expr = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new AssertionException($"{expr}: 기대값 <{expected}>, 실제값 <{actual}>");
        }
    }

    public static void True(bool condition, string? message = null, [CallerArgumentExpression(nameof(condition))] string? expr = null)
    {
        if (!condition)
        {
            throw new AssertionException(message ?? $"참이어야 함: {expr}");
        }
    }

    public static void False(bool condition, string? message = null, [CallerArgumentExpression(nameof(condition))] string? expr = null)
    {
        if (condition)
        {
            throw new AssertionException(message ?? $"거짓이어야 함: {expr}");
        }
    }

    public static void Null(object? value, [CallerArgumentExpression(nameof(value))] string? expr = null)
    {
        if (value is not null)
        {
            throw new AssertionException($"null이어야 함: {expr} = <{value}>");
        }
    }

    public static T NotNull<T>(T? value, [CallerArgumentExpression(nameof(value))] string? expr = null) where T : class
    {
        return value ?? throw new AssertionException($"null이면 안 됨: {expr}");
    }

    public static void Contains(string expectedSubstring, string? actual, [CallerArgumentExpression(nameof(actual))] string? expr = null)
    {
        if (actual is null || !actual.Contains(expectedSubstring, StringComparison.Ordinal))
        {
            throw new AssertionException($"{expr}에 '{expectedSubstring}'이(가) 없음. 실제: <{actual}>");
        }
    }

    public static TException Throws<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new AssertionException($"{typeof(TException).Name} 예외를 기대했지만 {ex.GetType().Name}: {ex.Message}");
        }

        throw new AssertionException($"{typeof(TException).Name} 예외가 발생하지 않음");
    }
}

public static class TestRunner
{
    public static int RunAll(Assembly assembly, string? filter)
    {
        var tests = assembly.GetTypes()
            .Where(t => t.IsClass && t.IsPublic)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m.GetCustomAttribute<TestAttribute>() is not null)
                .Select(m => (Type: t, Method: m)))
            .Where(x => filter is null || $"{x.Type.Name}.{x.Method.Name}".Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Type.Name, StringComparer.Ordinal)
            .ThenBy(x => x.Method.MetadataToken)
            .ToList();

        var failed = new List<string>();
        var sw = Stopwatch.StartNew();
        foreach (var (type, method) in tests)
        {
            var name = $"{type.Name}.{method.Name}";
            try
            {
                method.Invoke(null, null);
                Console.WriteLine($"  통과  {name}");
            }
            catch (TargetInvocationException ex) when (ex.InnerException is not null)
            {
                failed.Add(name);
                Console.WriteLine($"  실패  {name}\n        {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
                if (ex.InnerException is not AssertionException)
                {
                    Console.WriteLine(ex.InnerException.StackTrace);
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine($"{tests.Count}개 중 {tests.Count - failed.Count}개 통과, {failed.Count}개 실패 ({sw.ElapsedMilliseconds} ms)");
        return failed.Count == 0 && tests.Count > 0 ? 0 : 1;
    }
}
