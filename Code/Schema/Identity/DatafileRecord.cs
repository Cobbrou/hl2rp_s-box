#nullable enable

using System;

namespace Nexus.HL2.Identity;

/// <summary>
/// Persisted Combine citizen dossier keyed by CID (docs/04-mecaniques.md §4.2, docs/06-modele-donnees.md §6).
/// Stored via <see cref="Persistence.IPersistenceProvider"/> under collection <c>datafiles</c>.
/// Civil status is never persisted directly: it is derived from <see cref="LoyaltyPoints"/> and <see cref="Flags"/>.
/// </summary>
public sealed class DatafileRecord
{
	public const int CurrentSchemaVersion = 1;

	public int SchemaVersion { get; set; } = CurrentSchemaVersion;
	public string Cid { get; set; } = "";
	public Guid CharacterId { get; set; }
	public string CharacterName { get; set; } = "";
	public int LoyaltyPoints { get; set; }
	public List<string> Flags { get; set; } = new();
	public string? Housing { get; set; }
	public List<DatafileEntry> Entries { get; set; } = new();

	public bool HasFlag( string flag )
	{
		return Flags.Any( f => string.Equals( f, flag, StringComparison.OrdinalIgnoreCase ) );
	}

	public CivilStatus ComputeStatus()
	{
		if ( HasFlag( CivilStatusEvaluator.AnticitizenFlag ) )
			return CivilStatus.Anticitizen;
		if ( LoyaltyPoints < 0 )
			return CivilStatus.Suspect;
		if ( LoyaltyPoints >= CivilStatusEvaluator.CollaboratorThreshold )
			return CivilStatus.RecognizedCollaborator;
		if ( LoyaltyPoints >= CivilStatusEvaluator.LoyalistThreshold )
			return CivilStatus.Loyalist;

		return CivilStatus.Citizen;
	}
}
