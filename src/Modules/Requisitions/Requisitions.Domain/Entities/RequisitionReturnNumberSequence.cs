namespace Requisitions.Domain.Entities;

/// <summary>
/// Persistent monthly sequence for warehouse return numbers. The number
/// is reserved independently of the return transaction, so a failed
/// return may leave a gap but never reuses a number.
/// </summary>
public sealed class RequisitionReturnNumberSequence
{
    /// <summary>
    /// The monthly return sequence supports four digits. Reservations
    /// beyond this limit must fail instead of producing a number with
    /// another format.
    /// </summary>
    public const int MaximumMonthlyNumber = 9999;

    public int Year { get; private set; }

    public int Month { get; private set; }

    public int LastNumber { get; private set; }

    private RequisitionReturnNumberSequence()
    {
    }

    public RequisitionReturnNumberSequence(int year, int month)
    {
        if (year < 1 || year > 9999)
        {
            throw new ArgumentOutOfRangeException(nameof(year));
        }

        if (month < 1 || month > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(month));
        }

        Year = year;
        Month = month;
        LastNumber = 0;
    }

    public int GetNextNumber()
    {
        if (LastNumber >= MaximumMonthlyNumber)
        {
            throw new InvalidOperationException(
                $"The monthly return sequence has reached its maximum " +
                $"{MaximumMonthlyNumber} numbers for {Year:D4}-{Month:D2}. " +
                "No further return numbers can be generated for this month.");
        }

        LastNumber++;
        return LastNumber;
    }

    /// <summary>
    /// Builds the official return number: RTR-YYYYMM-####.
    /// </summary>
    public static string FormatNumber(int year, int month, int sequence)
    {
        if (year < 1 || year > 9999)
        {
            throw new ArgumentOutOfRangeException(nameof(year));
        }

        if (month < 1 || month > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(month));
        }

        if (sequence < 1 || sequence > MaximumMonthlyNumber)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sequence),
                $"The monthly sequence must be between 1 and " +
                $"{MaximumMonthlyNumber}.");
        }

        return $"RTR-{year:D4}{month:D2}-{sequence:D4}";
    }
}
