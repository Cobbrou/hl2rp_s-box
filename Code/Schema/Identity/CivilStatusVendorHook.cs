#nullable enable

using System;
using Nexus.Economy;

namespace Nexus.HL2.Identity;

/// <summary>
/// Enforces HL2 civic status restrictions on vendors tagged with <c>hl2.no_anticitizen</c>
/// or <c>hl2.min_status:&lt;status&gt;</c> (e.g. <c>hl2.min_status:loyalist</c>), keeping HL2 rules out of Framework.
/// </summary>
public sealed class CivilStatusVendorHook : GameObjectSystem<CivilStatusVendorHook>, IVendorHooks
{
	public const string NoAnticitizenTag = "hl2.no_anticitizen";
	public const string MinStatusPrefix = "hl2.min_status:";

	public CivilStatusVendorHook( Scene scene ) : base( scene )
	{
	}

	string? IVendorHooks.CanAccessVendor( PlayerContext ctx, VendorDefinition vendor )
	{
		if ( !ctx.HasCharacter )
			return null;

		var status = CivilStatusEvaluator.Evaluate( ctx.Character! );
		if ( vendor.HasTag( NoAnticitizenTag ) && status == CivilStatus.Anticitizen )
			return "err.hl2.vendor.anticitizen";

		foreach ( var tag in vendor.Tags )
		{
			if ( !tag.StartsWith( MinStatusPrefix, StringComparison.OrdinalIgnoreCase ) )
				continue;

			var requiredRaw = tag[MinStatusPrefix.Length..].Trim();
			if ( TryParseStatus( requiredRaw, out var required ) && status < required )
				return "err.hl2.vendor.status_required";
		}

		return null;
	}

	static bool TryParseStatus( string raw, out CivilStatus status )
	{
		switch ( raw.ToLowerInvariant() )
		{
			case "suspect":
				status = CivilStatus.Suspect;
				return true;
			case "citizen":
				status = CivilStatus.Citizen;
				return true;
			case "loyalist":
				status = CivilStatus.Loyalist;
				return true;
			case "collaborator":
				status = CivilStatus.RecognizedCollaborator;
				return true;
			default:
				status = CivilStatus.Citizen;
				return false;
		}
	}
}
