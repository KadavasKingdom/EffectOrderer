using CustomPlayerEffects;
using HarmonyLib;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Handlers;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace EffectOrderer.Managers;

internal class EffectManager(StatusEffectBase effect)
{
	// unsure why I don't see these used more, weak keys are nice to have
	private static readonly ConditionalWeakTable<StatusEffectBase, EffectManager> Instances = new();

	internal static EffectManager GetOrCreate(StatusEffectBase eff)
		=> Instances.GetValue(eff, _ => new(eff));

	/// <summary>
	/// Whether the current effect is temporarily disabled.
	/// </summary>
	private bool tempDisabled;

	/// <summary>
	/// Effect value before being temporarily disabled.
	/// </summary>
	private Effect preDisable = Effect.Zero;

	private Player Owner => Player.Get(effect.Hub);

	private PlayerEffectsController Controller => effect.Hub.playerEffectsController;

	// Current active effect (if temporarily disabled, the value before being temporarily disabled)
	Effect CurrentActive => tempDisabled ? preDisable : new(effect._intensity, effect._duration, effect._timeLeft);
	bool CurrentlyDisabled => effect.Intensity == 0 || (effect._timeLeft <= 0 && effect._duration != 0) || effect._timeLeft == -1f;

	// Intensity of permanent version of the effect
	internal byte permanentIntensity { get; private set; } = effect._duration == 0f ? effect._intensity : (byte)0;
	// Cancellable permanent effects (permanent but will be removed when an arbitrary event occurs) (an additional object tag is included)
	internal List<(byte, object)> cancellablePermanentIntensities = new();
	// All saved temporary effects, at most one for each intensity (you could have intensity 2 for 30s, and intensity 1 for 60s)
	// Does not include current effect
	private List<Effect> temporaryEffects = new();


	// use reflection to access a StatusEffectBase event (can't call them directly because John C# said so)
	void InvokeEvent(string eventName, params object[] parameters)
		=> AccessTools.StaticFieldRefAccess<StatusEffectBase, Delegate>(eventName)?.DynamicInvoke(parameters);

	void TempDisable(Action then)
	{
		TempDisable();
		then();
		TempReenable();
	}
	void TempDisable()
	{
		preDisable = CurrentActive;
		tempDisabled = true;
		if (!CurrentActive.IsInfinite)
			temporaryEffects.Add(CurrentActive);
		RawSetEffect(Effect.Zero);
	}

	void TempReenable()
	{
		RefreshEffect();
		tempDisabled = false;
		preDisable = Effect.Zero;
	}

	internal void AddHighestTemporary(byte intensity, float duration)
	{
		TempDisable(() =>
		{
			var highest = GetHighestTemporary();
			if (!temporaryEffects.Remove(highest))
			{
				temporaryEffects.Add(new(intensity, duration, duration));
				return;
			}
			int newIntensity = highest.Intensity + intensity;

			highest.Intensity = (byte)Mathf.Clamp(newIntensity, 0, effect.MaxIntensity);
			highest.Duration += duration;
			highest.TimeLeft += duration;
			temporaryEffects.Add(highest);
			return;
		});
	}




	internal bool RefreshEffect()
	{
		var highestEffect = GetHighestEffect();
		temporaryEffects.Remove(highestEffect);
		return UpdateCurrentEffect(highestEffect);
	}

	internal void AddTemporaryEffect(byte intensity, float duration)
	{
		TempDisable(() =>
		{
			if (temporaryEffects.Any(x => x.Intensity == intensity && x.TimeLeft >= duration))
				return;

			temporaryEffects.Add(new(intensity, duration, duration));
			temporaryEffects.RemoveAll(x => x.Intensity == intensity && x.TimeLeft < duration);
			return;
		});
	}

	internal void AddDurTemporaryEffect(byte intensity, float duration)
	{
		TempDisable(() =>
		{
			var currentTempEffect = temporaryEffects.Where(x => x.Intensity == intensity).FirstOrDefault();
			if (currentTempEffect != default)
				temporaryEffects.Remove(currentTempEffect);

			currentTempEffect.Intensity = intensity;
			currentTempEffect.Duration += duration;
			currentTempEffect.TimeLeft += duration;
			temporaryEffects.Add(currentTempEffect);
		});
	}


	internal void SetPermanentEffect(byte intensity)
	{
		if (intensity > permanentIntensity)
		{
			var oldIntensity = permanentIntensity;
			permanentIntensity = intensity;
			if (!RefreshEffect() && GetHighestEffect().Intensity == permanentIntensity)
				permanentIntensity = oldIntensity;
		}
	}

	// Change current effect to newEffect, calling events and such
	bool UpdateCurrentEffect(Effect newEffect)
		=> UpdateCurrentEffect(newEffect, out _);
	bool UpdateCurrentEffect(Effect newEffect, out Effect oldEffect)
	{
		oldEffect = CurrentActive;
		// set to old effect incase we were temporarily disabled
		RawSetEffect(oldEffect);
		// no need for sync or event calling if stuff is the exact same
		if (newEffect == oldEffect)
			return false;

		// call events and such
		PlayerEffectUpdatingEventArgs args = new(Owner.ReferenceHub, effect, newEffect.Intensity, newEffect.Duration);
		PlayerEvents.OnUpdatingEffect(args);

		if (!args.IsAllowed)
			return false;
		newEffect.Intensity = args.Intensity;
		newEffect.Duration = args.Duration;
		newEffect.TimeLeft += (args.Duration - newEffect.Duration);

		RawSetEffect(newEffect);
		if (!tempDisabled && oldEffect.Intensity > 0 && oldEffect.TimeLeft > 0f)
			temporaryEffects.Add(oldEffect);
		Controller.ServerSyncEffect(effect);
		PlayerEvents.OnUpdatedEffect(new(Owner.ReferenceHub, effect, newEffect.Intensity, newEffect.Duration));
		if (oldEffect.Intensity == 0 && newEffect.Intensity > 0)
		{
			effect.Enabled();
			InvokeEvent("OnEnabled", effect);
		}
		else if (newEffect.Intensity == 0 && oldEffect.Intensity > 0)
		{
			effect.Disabled();
			InvokeEvent("OnDisabled", effect);
		}

		if (oldEffect.Intensity != newEffect.Intensity)
		{
			effect.IntensityChanged(oldEffect.Intensity, newEffect.Intensity);
			InvokeEvent("OnIntensityChanged", effect, oldEffect.Intensity, newEffect.Intensity);
		}


		return true;
	}

	void RawSetEffect(Effect newEffect)
	{
		effect._intensity = newEffect.Intensity;
		effect._duration = newEffect.Duration;
		effect._timeLeft = newEffect.TimeLeft;
	}

	// Get highest intensity effect, including current one and permanent one
	Effect GetHighestEffect()
	{
		Effect highestEffect = CurrentlyDisabled ? Effect.Zero : CurrentActive;

		if (permanentIntensity >= highestEffect.Intensity)
			highestEffect = new(permanentIntensity, 0f, 0f);

		foreach (var perm in cancellablePermanentIntensities)
			if (perm.Item1 > highestEffect.Intensity)
				highestEffect = new(perm.Item1, 0f, 0f);

		var highestTemporary = GetHighestTemporary();
		if (highestTemporary.Intensity > highestEffect.Intensity)
			highestEffect = highestTemporary;


		return highestEffect;
	}

	// Highest intensity effect in temporaryEffects
	Effect GetHighestTemporary()
	{
		IEnumerable<Effect> highestBacked =
			from eff in temporaryEffects
			orderby eff.Intensity, eff.TimeLeft descending
			select eff;

		return highestBacked.FirstOrDefault();
	}

	// Replaces StatusEffectBase.SetState
	internal void SetState(byte intensity, float duration, bool addDuration)
	{
		if (intensity == 0)
		{
			DisableEffect();
			return;
		}

		if (intensity > effect._intensity && !effect.AllowEnabling)
			return; // vanilla behavior: preserve old intensity and continue with duration. this is jank. im not carrying this over.

		if (duration == 0)
		{
			SetPermanentEffect(intensity);
			return;
		}

		if (addDuration)
		{
			AddDurTemporaryEffect(intensity, duration);
			return;
		}

		AddTemporaryEffect(intensity, duration);
	}


	// Equivalent to StatusEffectBase.DisableEffect
	void DisableEffect()
	{
		temporaryEffects.Clear();
		cancellablePermanentIntensities.Clear();
		permanentIntensity = 0;
		if (effect._intensity != 0)
			RawSetEffect(new(effect._intensity, -1f, -1f));
		RefreshEffect();
	}

	// Replaces StatusEffectBase.Update
	internal void Update()
	{
		if (!effect.IsEnabled)
			return;

		if (effect._duration != 0f)
		{
			effect._timeLeft -= Time.deltaTime;
			if (effect._timeLeft < 0f)
			{
				RefreshEffect();
			}
		}

		if (!effect.IsEnabled)
			return;


		effect.OnEffectUpdate();
	}

	// Replaces StatusEffectBase.ForceIntensity
	internal void ForceIntensity(byte value)
	{
		if (value == effect._intensity)
			return;

		if (value == 0)
		{
			DisableEffect();
			return;
		}

		TempDisable(() =>
		{
			var highest = GetHighestEffect();
			if (highest.IsInfinite && highest.Intensity > 0)
				permanentIntensity = value;
			else
			{
				temporaryEffects.Remove(highest);
				highest.Intensity = value;
				temporaryEffects.Add(highest);
			}
		});
	}

	internal Action AddCancellablePermanentEffect(byte intensity)
	{
		var item = (intensity, new object());
		cancellablePermanentIntensities.Add(item);
		RefreshEffect();
		return () =>
		{
			cancellablePermanentIntensities.Remove(item);
			if (effect._intensity == item.intensity && effect._duration == 0f)
			{
				effect._timeLeft = -1f;
				effect._duration = -1f;
			}

			RefreshEffect();
		};
	}
}
