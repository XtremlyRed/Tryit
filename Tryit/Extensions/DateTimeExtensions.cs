namespace System;

/// <summary>
/// Provides extension methods for the DateTime structure to get the start and end of minutes, hours, days, months, and
/// years. Each method returns a DateTime object representing the respective boundary.
/// </summary>
public static class DateTimeExtensions
{
    /// <summary>
    /// Gets the minute begin.
    /// </summary>
    /// <param name="d">The date and time to round down.</param>
    /// <returns>The same date and hour/minute with seconds and milliseconds set to zero.</returns>
    public static DateTime GetMinuteBegin(this DateTime d)
    {
        return new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, 0);
    }

    /// <summary>
    /// Gets the minute end.
    /// </summary>
    /// <param name="d">The date and time to round up.</param>
    /// <returns>The start of the final millisecond of the minute containing <paramref name="d"/>.</returns>
    public static DateTime GetMinuteEnd(this DateTime d)
    {
        return new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, 0).AddMinutes(1).AddMilliseconds(-1);
    }

    /// <summary>
    /// Gets the hour begin.
    /// </summary>
    /// <param name="d">The date and time to round down.</param>
    /// <returns>The same date and hour with minutes, seconds, and milliseconds set to zero.</returns>
    public static DateTime GetHourBegin(this DateTime d)
    {
        return new DateTime(d.Year, d.Month, d.Day, d.Hour, 0, 0);
    }

    /// <summary>
    /// Gets the hour end.
    /// </summary>
    /// <param name="d">The date and time to round up.</param>
    /// <returns>The start of the final millisecond of the hour containing <paramref name="d"/>.</returns>
    public static DateTime GetHourEnd(this DateTime d)
    {
        return new DateTime(d.Year, d.Month, d.Day, d.Hour, 0, 0).AddHours(1).AddMilliseconds(-1);
    }

    /// <summary>
    /// Gets the day begin.
    /// </summary>
    /// <param name="d">The date and time to round down.</param>
    /// <returns>Midnight at the start of the calendar day containing <paramref name="d"/>.</returns>
    public static DateTime GetDayBegin(this DateTime d)
    {
        return new DateTime(d.Year, d.Month, d.Day);
    }

    /// <summary>
    /// Gets the day end.
    /// </summary>
    /// <param name="d">The date and time to round up.</param>
    /// <returns>The start of the final millisecond of the calendar day containing <paramref name="d"/>.</returns>
    public static DateTime GetDayEnd(this DateTime d)
    {
        return new DateTime(d.Year, d.Month, d.Day).AddDays(1).AddMilliseconds(-1);
    }

    /// <summary>
    /// Gets the month begin.
    /// </summary>
    /// <param name="d">The date and time to round down.</param>
    /// <returns>Midnight on the first day of the month containing <paramref name="d"/>.</returns>
    public static DateTime GetMonthBegin(this DateTime d)
    {
        return new DateTime(d.Year, d.Month, 1, 0, 0, 0);
    }

    /// <summary>
    /// Gets the month end.
    /// </summary>
    /// <param name="d">The date and time to round up.</param>
    /// <returns>The start of the final millisecond of the month containing <paramref name="d"/>.</returns>
    public static DateTime GetMonthEnd(this DateTime d)
    {
        return new DateTime(d.Year, d.Month, 1, 0, 0, 0).AddMonths(1).AddMilliseconds(-1);
    }

    /// <summary>
    /// Gets the year begin.
    /// </summary>
    /// <param name="d">The date and time to round down.</param>
    /// <returns>Midnight on January 1 of the year containing <paramref name="d"/>.</returns>
    public static DateTime GetYearBegin(this DateTime d)
    {
        return new DateTime(d.Year, 1, 1, 0, 0, 0);
    }

    /// <summary>
    /// Gets the year end.
    /// </summary>
    /// <param name="d">The date and time to round up.</param>
    /// <returns>The start of the final millisecond of the year containing <paramref name="d"/>.</returns>
    public static DateTime GetYearEnd(this DateTime d)
    {
        return new DateTime(d.Year, 1, 1, 0, 0, 0).AddYears(1).AddMilliseconds(-1);
    }
}
