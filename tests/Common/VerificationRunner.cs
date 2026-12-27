using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace NOVORA.Tests.Common;

internal sealed record VerificationCheck(
    string Suite,
    string Name,
    Func<Task> Execute,
    bool IsNative = false);

internal sealed class VerificationOptions
{
    public string? SuiteFilter { get; init; }
    public string? NameFilter { get; init; }
    public bool ListOnly { get; init; }
    public bool SkipNative { get; init; }
    public bool NativeOnly { get; init; }

    public static VerificationOptions Parse(string[] args)
    {
        string? suite = null;
        string? filter = null;
        bool listOnly = false;
        bool skipNative = false;
        bool nativeOnly = false;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--list":
                    listOnly = true;
                    break;
                case "--skip-native":
                    skipNative = true;
                    break;
                case "--native-only":
                    nativeOnly = true;
                    break;
                case "--suite" when i + 1 < args.Length:
                    suite = args[++i];
                    break;
                case "--filter" when i + 1 < args.Length:
                    filter = args[++i];
                    break;
                default:
                    if (arg.StartsWith("--suite=", StringComparison.Ordinal))
                        suite = arg["--suite=".Length..];
                    else if (arg.StartsWith("--filter=", StringComparison.Ordinal))
                        filter = arg["--filter=".Length..];
                    break;
            }
        }

        return new VerificationOptions
        {
            SuiteFilter = suite,
            NameFilter = filter,
            ListOnly = listOnly,
            SkipNative = skipNative,
            NativeOnly = nativeOnly
        };
    }
}

internal sealed class VerificationRunner
{
    private readonly string _platformTitle;
    private readonly List<VerificationCheck> _checks = new();

    public VerificationRunner(string platformTitle)
    {
        _platformTitle = platformTitle;
    }

    public void Add(string suite, string name, Action check, bool isNative = false)
    {
        _checks.Add(new VerificationCheck(suite, name, () =>
        {
            check();
            return Task.CompletedTask;
        }, isNative));
    }

    public void AddAsync(string suite, string name, Func<Task> check, bool isNative = false)
    {
        _checks.Add(new VerificationCheck(suite, name, check, isNative));
    }

    public async Task<int> RunAsync(string[] args)
    {
        VerificationOptions options = VerificationOptions.Parse(args);
        List<VerificationCheck> selected = _checks
            .Where(check => string.IsNullOrWhiteSpace(options.SuiteFilter) ||
                            string.Equals(check.Suite, options.SuiteFilter, StringComparison.OrdinalIgnoreCase))
            .Where(check => string.IsNullOrWhiteSpace(options.NameFilter) ||
                            check.Name.Contains(options.NameFilter, StringComparison.OrdinalIgnoreCase) ||
                            check.Suite.Contains(options.NameFilter, StringComparison.OrdinalIgnoreCase))
            .Where(check => !options.NativeOnly || check.IsNative)
            .Where(check => !options.SkipNative || !check.IsNative)
            .ToList();

        if (options.ListOnly)
        {
            Console.WriteLine($"[{_platformTitle}] {selected.Count} checks:");
            foreach (VerificationCheck check in selected)
            {
                string tag = check.IsNative ? " [native]" : "";
                Console.WriteLine($"  - [{check.Suite}] {check.Name}{tag}");
            }
            return 0;
        }

        if (selected.Count == 0)
        {
            Console.Error.WriteLine($"[{_platformTitle}] No verification checks matched the provided filters.");
            return 2;
        }

        Console.WriteLine($"=== NOVORA-LINK Verification: {_platformTitle} ({selected.Count} checks) ===");
        var totalWatch = Stopwatch.StartNew();
        int passed = 0;
        int failed = 0;

        foreach (VerificationCheck check in selected)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                await check.Execute().ConfigureAwait(false);
                watch.Stop();
                passed++;
                Console.WriteLine($"  [PASS] [{check.Suite}] {check.Name} ({watch.ElapsedMilliseconds} ms)");
            }
            catch (Exception ex)
            {
                watch.Stop();
                failed++;
                Console.Error.WriteLine($"  [FAIL] [{check.Suite}] {check.Name} ({watch.ElapsedMilliseconds} ms)");
                Console.Error.WriteLine($"         {ex.GetType().Name}: {ex.Message}");
                if (ex.InnerException is not null)
                    Console.Error.WriteLine($"         Inner {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
            }
        }

        totalWatch.Stop();
        Console.WriteLine(
            $"=== {_platformTitle}: {passed} passed, {failed} failed ({totalWatch.ElapsedMilliseconds} ms) ===");
        return failed == 0 ? 0 : 1;
    }
}

internal static class Assert
{
    public static void True(bool condition, string message = "Expected condition to be true.")
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    public static void False(bool condition, string message = "Expected condition to be false.")
    {
        if (condition)
            throw new InvalidOperationException(message);
    }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException(
                message ?? $"Expected '{expected}' but got '{actual}'.");
    }

    public static void NotEqual<T>(T notExpected, T actual, string? message = null)
    {
        if (EqualityComparer<T>.Default.Equals(notExpected, actual))
            throw new InvalidOperationException(
                message ?? $"Did not expect '{actual}'.");
    }

    public static void NotNull(object? value, string message = "Expected non-null value.")
    {
        if (value is null)
            throw new InvalidOperationException(message);
    }

    public static void Null(object? value, string message = "Expected null value.")
    {
        if (value is not null)
            throw new InvalidOperationException($"{message} Actual: '{value}'.");
    }

    public static void Contains(string expectedSubstring, string? actual, string? message = null)
    {
        if (actual is null || !actual.Contains(expectedSubstring, StringComparison.Ordinal))
            throw new InvalidOperationException(
                message ?? $"Expected '{actual}' to contain '{expectedSubstring}'.");
    }

    public static TException Throws<TException>(Action action, string? message = null)
        where TException : Exception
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
            throw new InvalidOperationException(
                message ?? $"Expected {typeof(TException).Name} but got {ex.GetType().Name}: {ex.Message}", ex);
        }

        throw new InvalidOperationException(
            message ?? $"Expected {typeof(TException).Name} to be thrown, but no exception occurred.");
    }

    public static async Task<TException> ThrowsAsync<TException>(Func<Task> action, string? message = null)
        where TException : Exception
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (TException ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                message ?? $"Expected {typeof(TException).Name} but got {ex.GetType().Name}: {ex.Message}", ex);
        }

        throw new InvalidOperationException(
            message ?? $"Expected {typeof(TException).Name} to be thrown, but no exception occurred.");
    }

    public static void SequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual, string? message = null)
    {
        T[] left = expected.ToArray();
        T[] right = actual.ToArray();
        if (!left.SequenceEqual(right))
            throw new InvalidOperationException(
                message ?? $"Sequence mismatch. Expected [{string.Join(", ", left)}], got [{string.Join(", ", right)}].");
    }
}

internal sealed class ManualTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;
    private long _timestampTicks;

    public ManualTimeProvider(DateTimeOffset? startUtc = null)
    {
        _utcNow = startUtc ?? new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        _timestampTicks = 1_000_000;
    }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override DateTimeOffset GetUtcNow() => _utcNow;
    public override long GetTimestamp() => _timestampTicks;

    public void Advance(TimeSpan delta)
    {
        if (delta < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(delta));
        _utcNow += delta;
        _timestampTicks += delta.Ticks;
    }
}
