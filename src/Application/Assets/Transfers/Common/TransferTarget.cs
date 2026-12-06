namespace ERP_Government.Application.Assets.Transfers.Common;

/// <summary>
/// A destination the caller either did not mention, named empty, or set (FR-054,
/// data-model §6.2). A bare <c>null</c> cannot say whether the caller meant "no
/// intent" or "clear this assignment", so the tri-state carries the intent and
/// the handler materialises it against the card.
/// </summary>
/// <param name="IsSpecified">True when the caller mentioned this destination at all.</param>
/// <param name="Value">
/// The requested value; <see langword="null"/> when the destination was specified
/// as empty, which clears the assignment.
/// </param>
public readonly record struct TransferTarget(bool IsSpecified, int? Value)
{
    /// <summary>The default: the destination was omitted, so the assignment stays as it is.</summary>
    public static TransferTarget Unspecified => default;

    /// <summary>The destination was named empty: clear the assignment.</summary>
    public static TransferTarget Clear => new(true, null);

    /// <summary>The destination was set to a concrete value.</summary>
    public static TransferTarget Set(int value) => new(true, value);
}
