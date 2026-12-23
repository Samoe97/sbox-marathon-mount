namespace Marathon.Game;

/// <summary>
/// How much of a map is there at once. Meshes and collision take the memory, some 5 GB on a large map; its textures take only
/// half a gigabyte, so these are the same for everyone.
/// </summary>
/// <param name="Detail">Share of the game's distance within which pieces have their finest level.</param>
/// <param name="Sight">Share of the distance at which pieces that aren't large are there, on top of <see cref="MapKind.Sight"/>.</param>
/// <param name="Solid">Share of <see cref="MapKind.Solid"/>.</param>
/// <param name="Kept">How much farther, in metres, pieces are kept than they are seen.</param>
/// <param name="Lamps">Most lamps lit at once.</param>
internal sealed record MapQuality( string Name, float Detail, float Sight, float Solid, float Kept, int Lamps )
{
	static readonly MapQuality Low = new( "low", 0.35f, 0.45f, 0.55f, 20, 50 ), Medium = new( "medium", 0.65f, 0.7f, 0.75f, 35, 80 ), High = new( "high", 1, 1, 1, 50, 120 );

	public static MapQuality Current => MapSettings.Quality switch
	{
		1 => Low,
		2 => Medium,
		3 => High,
		_ => Fitting( Sandbox.Engine.SystemInfo.TotalMemory / 1e9f, Sandbox.Engine.SystemInfo.GpuMemory / 1e9f ),
	};

	/// <summary>What suits a computer with this much memory, in GB. 0 is unknown.</summary>
	static MapQuality Fitting( float memory, float video )
	{
		if ( memory is > 0 and < 14 || video is > 0 and < 5 ) return Low;
		return memory is > 0 and < 28 || video is > 0 and < 7.5f ? Medium : High;
	}
}

public static partial class MapSettings
{
	[ConVar( "marathon_map_quality", ConVarFlags.Saved, Help = "How much of a Marathon map is there at once: 0 by the computer's memory, 1 low, 2 medium, 3 high. Counts from the next map on." )]
	public static int Quality { get; set; }
}
