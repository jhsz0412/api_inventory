using System.Globalization;

namespace Inventory.Domain.Entities;

/// <summary>
/// Persisted, single-row counter that reserves stock numbers for
/// <see cref="InventoryItem"/> records.
/// </summary>
/// <remarks>
/// The counter is stored independently of the inventory items table so that a
/// number is never reused after an item is deactivated or permanently deleted.
/// </remarks>
public sealed class InventoryItemNumberSequence
{
    public const int SingletonId = 1;

    public const int MaximumStockNumber = 999999;

    public int Id { get; private set; }

    public int LastNumber { get; private set; }

    private InventoryItemNumberSequence()
    {
    }

    public InventoryItemNumberSequence(int id)
    {
        if (id != SingletonId)
            throw new ArgumentOutOfRangeException(
                nameof(id),
                $"The inventory stock number sequence must use id {SingletonId}.");

        Id = id;
        LastNumber = 0;
    }

    /// <summary>
    /// Reserves the next stock number and returns it as six digits.
    /// </summary>
    public string GetNextStockNumber()
    {
        if (LastNumber >= MaximumStockNumber)
            throw new InvalidOperationException(
                "The inventory stock number sequence is exhausted. " +
                $"No stock number greater than {MaximumStockNumber} can be assigned.");

        LastNumber++;

        return FormatStockNumber(LastNumber);
    }

    public static string FormatStockNumber(int number)
    {
        if (number < 1 || number > MaximumStockNumber)
            throw new ArgumentOutOfRangeException(
                nameof(number),
                number,
                $"A stock number must be between 1 and {MaximumStockNumber}.");

        return number.ToString("D6", CultureInfo.InvariantCulture);
    }
}
