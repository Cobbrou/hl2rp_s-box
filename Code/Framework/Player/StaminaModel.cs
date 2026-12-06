#nullable enable

using System;

namespace Nexus.Player;

/// <summary>
/// Sprint and jump stamina, in pure C# (docs/04-mecaniques.md §8). Sprinting drains it, a jump costs a chunk, and it
/// refills after a short rest. Once emptied the player is winded: no sprint until it is back above
/// <see cref="RecoverThreshold"/>, so holding the run key does not stutter between sprint and walk.
/// </summary>
public sealed class StaminaModel
{
	public float Max { get; init; } = 100f;

	/// <summary>
	/// Stamina lost per second of sprinting.
	/// </summary>
	public float SprintDrainPerSecond { get; init; } = 12f;

	/// <summary>
	/// Stamina a jump costs. A jump is refused below this.
	/// </summary>
	public float JumpCost { get; init; } = 15f;

	/// <summary>
	/// Stamina regained per second once resting.
	/// </summary>
	public float RegenPerSecond { get; init; } = 14f;

	/// <summary>
	/// Seconds without sprinting or jumping before stamina starts to refill.
	/// </summary>
	public float RegenDelay { get; init; } = 1.2f;

	/// <summary>
	/// Share of <see cref="Max"/> a winded player must recover before sprinting again.
	/// </summary>
	public float RecoverThreshold { get; init; } = 0.3f;

	public float Value { get; private set; } = float.NaN;

	/// <summary>
	/// True after stamina hit zero, until it is back above <see cref="RecoverThreshold"/>.
	/// </summary>
	public bool IsWinded { get; private set; }

	float sinceUse = float.MaxValue;

	public float Fraction => Max <= 0f ? 1f : Current / Max;

	public bool CanSprint => !IsWinded && Current > 0f;

	public bool CanJump => Current >= JumpCost;

	float Current => float.IsNaN( Value ) ? Max : Value;

	/// <summary>
	/// Advance by <paramref name="seconds"/>, sprinting or not.
	/// </summary>
	public void Tick( float seconds, bool sprinting )
	{
		if ( seconds <= 0f )
			return;

		var value = Current;
		if ( sprinting && CanSprint )
		{
			sinceUse = 0f;
			value -= SprintDrainPerSecond * seconds;
			if ( value <= 0f )
			{
				value = 0f;
				IsWinded = true;
			}
		}
		else
		{
			sinceUse += seconds;
			if ( sinceUse >= RegenDelay )
				value += RegenPerSecond * seconds;
		}

		Value = Math.Clamp( value, 0f, Max );

		if ( IsWinded && Value >= Max * RecoverThreshold )
			IsWinded = false;
	}

	/// <summary>
	/// Pay for a jump. Returns false (nothing spent) if there is not enough stamina.
	/// </summary>
	public bool TryJump()
	{
		if ( !CanJump )
			return false;

		Value = Current - JumpCost;
		sinceUse = 0f;
		if ( Value <= 0f )
			IsWinded = true;
		return true;
	}

	public void Refill()
	{
		Value = Max;
		IsWinded = false;
		sinceUse = float.MaxValue;
	}
}
