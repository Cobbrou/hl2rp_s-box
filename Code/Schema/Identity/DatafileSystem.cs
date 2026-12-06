#nullable enable

using System;
using System.Threading.Tasks;
using Nexus.Accounts;
using Nexus.Characters;
using Nexus.Commands;

namespace Nexus.HL2.Identity;

/// <summary>
/// Scene system managing Combine datafiles: loads persisted files at boot, auto-creates datafiles for
/// every citizen with a CID, clears client caches on character unload and exposes <c>/datafile</c> &amp; <c>/bol</c>.
/// </summary>
public sealed class DatafileSystem : GameObjectSystem<DatafileSystem>, ICharacterHooks, ICommandHooks
{
	public DatafileService Service { get; } = new();

	readonly List<CharacterRecord> indexedCharacters = new();
	bool initialized;
	bool clientComponentAdded;

	public DatafileSystem( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 0, OnUpdate, "DatafileSystem" );
	}

	void OnUpdate()
	{
		var server = Scene.Get<NexusServer>();
		if ( server is null )
			return;

		if ( !clientComponentAdded )
		{
			server.GameObject.GetOrAddComponent<DatafileClient>();
			clientComponentAdded = true;
		}

		if ( !Networking.IsHost || !server.IsReady || initialized )
			return;

		initialized = true;
		_ = InitializeHost( server );
	}

	async Task InitializeHost( NexusServer server )
	{
		await Service.LoadAll( server );

		// Ensure every indexed citizen character already has a searchable datafile on disk.
		foreach ( var character in indexedCharacters.ToList() )
		{
			if ( character.Status == CharacterStatus.Active && CidSystem.GetCid( character ) is not null )
				await Service.EnsureForCharacter( server, character );
		}

		indexedCharacters.Clear();
	}

	void ICharacterHooks.OnCharacterIndexed( CharacterRecord character )
	{
		if ( !initialized )
			indexedCharacters.Add( character );
	}

	void ICharacterHooks.OnCharacterCreated( AccountSession account, CharacterRecord character )
	{
		var server = Scene.Get<NexusServer>();
		if ( server is not null && initialized )
			_ = Service.EnsureForCharacter( server, character );
	}

	void ICharacterHooks.OnCharacterLoaded( AccountSession account, CharacterRecord character )
	{
		var server = Scene.Get<NexusServer>();
		if ( server is not null && initialized )
			_ = Service.EnsureForCharacter( server, character );
	}

	void ICharacterHooks.OnCharacterUnloaded( AccountSession account, CharacterRecord character )
	{
		DatafileNet.SendClear( account.Connection );
	}

	void ICommandHooks.RegisterCommands( CommandRegistry registry )
	{
		registry.Register( new CommandDefinition
		{
			Name = "datafile",
			Aliases = new[] { "df" },
			Permission = DatafileService.ViewPermission,
			Arguments = new[] { new CommandArgument( "query", CommandArgumentType.Text ) },
			HelpKey = "cmd.datafile.help",
			Handler = ctx =>
			{
				var query = ctx.GetText( "query" );
				var matches = Service.Search( query, limit: 5 );
				if ( matches.Count == 0 )
					return CommandResult.Fail( "err.hl2.datafile.not_found" );

				var first = Service.GetByCid( matches[0].Cid );
				if ( first is null )
					return CommandResult.Fail( "err.hl2.datafile.not_found" );

				var status = first.ComputeStatus();
				return CommandResult.Success( "hl2.datafile.summary_line", new Dictionary<string, string>
				{
					["Cid"] = first.Cid,
					["Name"] = first.CharacterName,
					["Status"] = CivilStatusEvaluator.GetLabelKey( status ),
					["Lp"] = first.LoyaltyPoints.ToString(),
					["Entries"] = first.Entries.Count.ToString()
				} );
			}
		} );

		registry.Register( new CommandDefinition
		{
			Name = "bol",
			Permission = DatafileService.ViewPermission,
			HelpKey = "cmd.bol.help",
			Handler = ctx =>
			{
				var bols = Service.ListActiveBols();
				if ( bols.Count == 0 )
					return CommandResult.Success( "hl2.datafile.bol_none" );

				var list = string.Join( ", ", bols.Select( b => $"#{b.Cid} {b.CharacterName}" ) );
				return CommandResult.Success( "hl2.datafile.bol_list", new Dictionary<string, string>
				{
					["Count"] = bols.Count.ToString(),
					["List"] = list
				} );
			}
		} );
	}
}
