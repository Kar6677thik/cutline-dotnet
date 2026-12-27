namespace Cutline.Core.Domain;

/// <summary>A span of wall-clock time that is known to run forwards.</summary>
public sealed record TimeInterval
{
    private TimeInterval(DateTimeOffset start, DateTimeOffset finish) => (Start, Finish) = (start, finish);

    public DateTimeOffset Start { get; }

    public DateTimeOffset Finish { get; }

    public TimeSpan Length => Finish - Start;

    /// <summary>Returns null when either end is missing or they contradict each other, so bad input cannot become evidence.</summary>
    public static TimeInterval? Create(DateTimeOffset? start, DateTimeOffset? finish) =>
        start is { } from && finish is { } to && from <= to ? new TimeInterval(from, to) : null;

    public bool Contains(TimeInterval other, TimeSpan tolerance)
    {
        ArgumentNullException.ThrowIfNull(other);
        return other.Start >= Start - tolerance && other.Finish <= Finish + tolerance;
    }
}
