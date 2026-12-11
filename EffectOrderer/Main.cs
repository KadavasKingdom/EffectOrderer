using HarmonyLib;
using LabApi.Loader.Features.Plugins;

namespace EffectOrderer;

/// <summary>
/// The main entry point for EffectOrderer.
/// </summary>
internal sealed class Main : Plugin
{
	private Harmony? harmony;

	/// <inheritdoc/>
	public override string Name => "EffectOrderer";

	/// <inheritdoc/>
	public override string Description => "Manages permanent and temporary effects";

	/// <inheritdoc/>
	public override string Author => "KadavasKingdom";

	/// <inheritdoc/>
	public override Version Version => Versioning.Version;

	/// <inheritdoc/>
	public override Version RequiredApiVersion { get; } = new(LabApi.Features.LabApiProperties.CompiledVersion);

	/// <inheritdoc/>
	public override void Enable()
	{
		harmony = new(Name);
		harmony.PatchAll();
	}

	/// <inheritdoc/>
	public override void Disable()
	{
		harmony!.UnpatchAll(Name);
	}
}
