namespace EffectOrderer;

/// <summary>
/// The cached effect values.
/// </summary>
/// <param name="Intensity">Intensity of the effect.</param>
/// <param name="Duration">Duration of the effect.</param>
/// <param name="TimeLeft">The time left of the effect.</param>
internal record struct Effect(byte Intensity, float Duration, float TimeLeft)
{
	/// <summary>
	/// Gets the zero'd effect.
	/// </summary>
	public static readonly Effect Zero = new(0, 0f, 0f);

	/// <summary>
	/// Gets a value indicating whether the effect is infinite.
	/// </summary>
	public readonly bool IsInfinite => Duration == 0f;
}
