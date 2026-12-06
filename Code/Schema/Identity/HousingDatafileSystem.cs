#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Characters;
using Nexus.Doors;

namespace Nexus.HL2.Identity;

/// <summary>
/// Keeps <see cref="DatafileRecord.Housing"/> in step with assigned doors (docs/04-mecaniques.md §6):
/// <c>/doorassign</c> registers the apartment in the citizen's dossier, and losing the door (unassign or
/// reassignment to someone else) clears it. Each change leaves a <c>housing</c> system entry. Host only.
/// </summary>
public sealed class HousingDatafileSystem : GameObjectSystem<HousingDatafileSystem>, IDoorHooks
{
	public HousingDatafileSystem( Scene scene ) : base( scene )
	{
	}

	void IDoorHooks.OnDoorAssigned( DoorComponent door, CharacterRecord character, IReadOnlyList<Guid> previousCharacterIds, LogActor actor )
	{
		_ = Apply( door, character, previousCharacterIds, actor );
	}

	void IDoorHooks.OnDoorUnassigned( DoorComponent door, IReadOnlyList<Guid> previousCharacterIds, LogActor actor )
	{
		_ = Apply( door, null, previousCharacterIds, actor );
	}

	async Task Apply( DoorComponent door, CharacterRecord? occupant, IReadOnlyList<Guid> previousCharacterIds, LogActor actor )
	{
		var server = Scene.Get<NexusServer>();
		var datafiles = DatafileSystem.Current?.Service;
		if ( server is null || !server.IsReady || datafiles is null )
			return;

		var housing = door.DoorId;
		try
		{
			foreach ( var previousId in previousCharacterIds )
			{
				var record = datafiles.GetByCharacter( previousId );
				if ( record is null || !string.Equals( record.Housing, housing, StringComparison.OrdinalIgnoreCase ) )
					continue;

				await datafiles.UpdateHousing( server, record, null, Phrase( "hl2.datafile.housing_removed", housing ) );
				Log( server, record, null, actor );
			}

			// Only citizens with a CID have a dossier: a Combine unit assigned a door gets nothing here.
			if ( occupant is null )
				return;

			var dossier = await datafiles.EnsureForCharacter( server, occupant );
			if ( dossier is null )
				return;

			await datafiles.UpdateHousing( server, dossier, housing, Phrase( "hl2.datafile.housing_assigned", housing ) );
			Log( server, dossier, housing, actor );
		}
		catch ( Exception e )
		{
			server.Logger?.Write( "hl2.datafile.error", $"Housing update for door '{housing}' failed: {e.Message}", actor );
		}
	}

	// System entries are written in the server's language, like the other automatic entries (rations).
	static string Phrase( string key, string housing ) => Language.GetPhrase( key, new Dictionary<string, object> { ["Housing"] = housing } );

	static void Log( NexusServer server, DatafileRecord record, string? housing, LogActor actor )
	{
		server.Logger?.Write( "hl2.datafile.housing",
			housing is null ? $"Housing cleared on CID #{record.Cid}" : $"Housing '{housing}' registered on CID #{record.Cid}",
			actor,
			target: new LogActor { CharacterId = record.CharacterId, Name = record.CharacterName },
			payload: new Dictionary<string, object?> { ["cid"] = record.Cid, ["housing"] = housing } );
	}
}
