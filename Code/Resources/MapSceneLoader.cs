using System.Text.Json.Nodes;
using Sandbox.Mounting;

namespace Marathon;

/// <summary>
/// A map as a scene: its light, its sky, places to spawn and a <see cref="Game.MarathonMap"/>, which reads the rest
/// from the packages once the scene is running. s&amp;box's map picker lists it.
/// </summary>
internal sealed class MapSceneLoader( MapKind kind ) : ResourceLoader<MarathonMount>, ITitleProvider
{
	public string Title => kind.Title;

	protected override object Load()
	{
		int count = 0;
		// Every player's copy has to name its objects alike.
		string Id() => new Guid( (int)kind.Tag, 0x4D52, 0x5448, BitConverter.GetBytes( (long)++count ) ).ToString();

		JsonObject Thing( string name, Vector3 at, Rotation turn, string tags, params JsonNode[] components ) => new()
		{
			["__guid"] = Id(), ["__version"] = 2, ["Flags"] = 0, ["Name"] = name, ["Enabled"] = true, ["Tags"] = tags, ["NetworkMode"] = 2,
			["Position"] = Json.ToNode( at ), ["Rotation"] = Json.ToNode( turn ), ["Scale"] = "1,1,1",
			["Components"] = new JsonArray( components ), ["Children"] = new JsonArray(),
		};
		JsonObject Part( string type, params (string Key, JsonNode Value)[] values )
		{
			var part = new JsonObject { ["__type"] = type, ["__guid"] = Id(), ["__enabled"] = true };
			foreach ( var (key, value) in values ) part[key] = value;
			return part;
		}

		var sky = new JsonObject { ["Id"] = "e05fd285-6edd-4c7b-9b31-8a41a0265c3e", ["Path"] = "materials/skybox/skybox_day_01.vmat" };
		var things = new List<JsonObject>
		{
			Thing( kind.Title, 0, Rotation.Identity, "world", Part( "Marathon.Game.MarathonMap", ("Map", kind.Id) ) ),
			Thing( "Sun", 0, Rotation.From( 48, 35, 0 ), "light_directional", Part( "Sandbox.DirectionalLight", ("LightColor", "0.98,0.94,0.86,1"), ("Shadows", true) ) ),
			Thing( "Sky", 0, Rotation.Identity, "skybox", Part( "Sandbox.SkyBox2D", ("SkyMaterial", sky), ("SkyIndirectLighting", true) ) ),
		};
		foreach ( var (at, yaw) in Host.MapSpawns( kind ) )
			things.Add( Thing( "Spawn", at, Rotation.FromYaw( yaw ), "", Part( "Sandbox.SpawnPoint" ) ) );
		// Numbers made in code keep their exact type; ones read from text can be read back as any.
		return new SceneFile { GameObjects = things.Select( t => JsonNode.Parse( t.ToJsonString() ).AsObject() ).ToArray(), SceneProperties = new JsonObject() };
	}
}
