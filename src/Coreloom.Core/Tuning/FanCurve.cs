namespace Coreloom.Core.Tuning;

/// <summary>A point of a fan curve: at this temperature (°C) the fans run at this speed (%).</summary>
public readonly record struct FanPoint(int Celsius, int Percent);

/// <summary>
/// Fan curves (since 1.9.6): the user's points, made safe, and the speed for a temperature. Safety comes first: the
/// curve only rises with temperature, it can't go under the speed the card allows, from 80 °C it is at least 70 % and
/// from 87 °C it is always 100 %, whatever the points say. The card's own thermal protection (slowing down, then
/// shutting off) stays in force underneath in any case.
/// </summary>
public static class FanCurves
{
    public const int MinCelsius = 20;
    public const int MaxCelsius = 95;
    public const int HotCelsius = 80;
    public const int HotFloorPercent = 70;
    public const int FullCelsius = 87;

    /// <summary>Slightly quieter than most cards' own curve at idle, a little more air under load.</summary>
    public static IReadOnlyList<FanPoint> Default { get; } =
    [
        new(35, 30), new(50, 38), new(60, 48), new(70, 62), new(78, 75), new(85, 95),
    ];

    /// <summary>The points sorted, inside the card's range, never falling as it gets hotter, with the hot floors applied.</summary>
    public static List<FanPoint> Normalize(IEnumerable<FanPoint>? points, int minPercent = 0, int maxPercent = 100)
    {
        var list = (points ?? Default)
            .Select(p => new FanPoint(Math.Clamp(p.Celsius, MinCelsius, MaxCelsius), Math.Clamp(p.Percent, 0, 100)))
            .GroupBy(p => p.Celsius)
            .Select(g => g.MaxBy(p => p.Percent))
            .OrderBy(p => p.Celsius)
            .Take(8)
            .ToList();
        if (list.Count < 2)
        {
            list = [.. Default];
        }

        int floor = Math.Clamp(minPercent, 0, 100);
        int ceiling = Math.Clamp(maxPercent, floor, 100);
        int previous = 0;
        for (int i = 0; i < list.Count; i++)
        {
            int percent = Math.Clamp(Math.Max(list[i].Percent, Safety(list[i].Celsius)), floor, ceiling);
            percent = Math.Max(percent, previous);
            list[i] = list[i] with { Percent = percent };
            previous = percent;
        }

        return list;
    }

    /// <summary>The least the fans may run at a temperature, whatever the curve says.</summary>
    public static int Safety(int celsius) => celsius >= FullCelsius ? 100 : celsius >= HotCelsius ? HotFloorPercent : 0;

    /// <summary>The curve's speed at a temperature (straight lines between points, flat beyond the ends), safety included.</summary>
    public static int Evaluate(IReadOnlyList<FanPoint> curve, double celsius)
    {
        ArgumentNullException.ThrowIfNull(curve);
        int safety = Safety((int)Math.Floor(celsius));
        if (curve.Count == 0)
        {
            return Math.Max(safety, 100);
        }

        double percent;
        if (celsius <= curve[0].Celsius)
        {
            percent = curve[0].Percent;
        }
        else if (celsius >= curve[^1].Celsius)
        {
            percent = curve[^1].Percent;
        }
        else
        {
            percent = curve[^1].Percent;
            for (int i = 1; i < curve.Count; i++)
            {
                if (celsius <= curve[i].Celsius)
                {
                    var (a, b) = (curve[i - 1], curve[i]);
                    double t = (celsius - a.Celsius) / Math.Max(1, b.Celsius - a.Celsius);
                    percent = a.Percent + ((b.Percent - a.Percent) * t);
                    break;
                }
            }
        }

        return Math.Max(safety, (int)Math.Round(percent));
    }

    /// <summary>
    /// The speed to set now, from the last one: up at once when it gets hotter, down only once the temperature is 3 °C
    /// under what the current speed needs, and then by at most 5 points a second, so the fans don't hunt up and down.
    /// </summary>
    public static int Next(IReadOnlyList<FanPoint> curve, double celsius, int? previous)
    {
        int wanted = Evaluate(curve, celsius);
        if (previous is not int last || wanted >= last)
        {
            return wanted;
        }

        int cooler = Evaluate(curve, celsius + 3);
        return cooler >= last ? last : Math.Max(cooler, last - 5);
    }
}
