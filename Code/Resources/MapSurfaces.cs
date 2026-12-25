namespace Marathon;

/// <summary>
/// What a map's plain, solid parts are made of: three materials for all of them (marathon_map.shader), one with holes, one that light shines through and one with neither, and a table with a row for each of the
/// game's. A block of a map is then three meshes at most, however many materials it has, and the renderer has a tenth of the entries to go over.
/// A row can also change at any time without the renderer noticing, which it does when a material changes.
/// </summary>
internal sealed class MapSurfaces
{
	/// <summary>A material, and the row of the table a point drawn with it names; 0 for a material that has no table.</summary>
	public readonly record struct Surface( Material Material, int Row );

	const int Fields = 5, Rows = 4096;
	/// <summary>Rows that are looked at in a frame, for textures whose number has changed.</summary>
	const int Checked = 64;

	readonly Dictionary<(uint, bool, int), Task<Surface>> _known = new();
	/// <summary>Colour, normal and surface of each row. The table alone wouldn't keep them.</summary>
	readonly List<Texture[]> _textures = [null];
	readonly List<Vector4[]> _rows = [null];
	readonly Texture _table;
	readonly Material _solid, _cutout, _through;
	int _next;

	/// <summary>In how many frames all textures in use are named once.</summary>
	const int Rounds = 8;
	/// <summary>How many points across each texture is to be seen with, for what is around the camera now and for what will be.</summary>
	Dictionary<Texture, int> _wanted = new();
	readonly List<(Texture Texture, int Size)> _used = new();
	int _round;

	/// <summary>Only on the main thread.</summary>
	public MapSurfaces()
	{
		_table = Texture.Create( Fields, Rows, ImageFormat.RGBA32323232F ).WithName( "marathon_map_surfaces" ).Finish();
		_solid = Make( "marathon_map" );
		_cutout = Make( "marathon_map_cutout" );
		_cutout.SetFeature( "F_CUTOUT", 1 );
		_through = Make( "marathon_map_through" );
		_through.SetFeature( "F_THROUGH", 1 );

		Material Make( string name )
		{
			var made = Material.Create( name, "shaders/marathon_map.shader" );
			made.Set( "Table", _table );
			return made;
		}
	}

	/// <summary>Whether one of the game's materials can be a row. The others need another state of the renderer, or could not be worked out.</summary>
	public static bool Fits( MaterialBake bake ) => bake is { Blended: false, Sways: false, Hidden: false } and ({ Translucency: 0 } or { Cutout: false });

	/// <summary>What is known of a material, or what makes it; everyone else who needs it waits for the same.</summary>
	public Task<Surface> Of( (uint Hash, bool Overlay, int Paint) key, Func<Task<Surface>> make )
	{
		lock ( _known ) return _known.TryGetValue( key, out var known ) ? known : _known[key] = make();
	}

	/// <summary>Adds a row. Only on the main thread.</summary>
	/// <returns>Null if the table is full.</returns>
	public Surface? Add( MarathonMount mount, MaterialBake bake )
	{
		if ( _rows.Count == Rows ) return null;
		_rows.Add( null );
		_textures.Add( null );
		Set( mount, _rows.Count - 1, bake );
		return new( bake.Cutout ? _cutout : bake.Translucency > 0 ? _through : _solid, _rows.Count - 1 );
	}

	/// <summary>Changes a row. Only on the main thread.</summary>
	public void Set( MarathonMount mount, int row, MaterialBake bake )
	{
		var (color, normal, surface) = MaterialBuilder.Textures( mount, bake );
		_textures[row] = [color ?? Texture.White, normal, surface];
		_rows[row] =
		[
			Numbers( row, bake.SurfaceFile is null ? 3 : 2 ),
			new Vector4( bake.Scale, bake.Glow ),
			new Vector4( bake.Offset, 1 - bake.Smoothness ),
			new Vector4( bake.Metalness, bake.Translucency, bake.MetalFit.x, bake.MetalFit.y ),
			new Vector4( bake.SmoothFit.x, bake.SmoothFit.y, bake.GlowFit.x, bake.GlowFit.y ),
		];
		Write( row );
	}

	/// <summary>The numbers the graphics card knows a row's textures by. A picture's colours are read from the one after its own.</summary>
	Vector4 Numbers( int row, float layout )
	{
		var textures = _textures[row];
		return new( textures[0].Index + 1, textures[1]?.Index ?? 0, textures[2]?.Index ?? 0, layout );
	}

	void Write( int row ) => _table.Update<Vector4>( _rows[row], 0, row, Fields, 1 );

	/// <summary>Says that a picture of a row will be seen this many points wide; see <see cref="Turn"/>.</summary>
	public void Want( int row, float size )
	{
		foreach ( var texture in _textures[row] )
			if ( texture is not null && texture.Width > 1 && size > _wanted.GetValueOrDefault( texture ) ) _wanted[texture] = (int)Math.Min( size, 8192 );
	}

	/// <summary>Puts all that was said with <see cref="Want"/> in place of what was said before.</summary>
	public void Turn()
	{
		_used.Clear();
		foreach ( var (texture, size) in _wanted ) _used.Add( (texture, size) );
		_wanted.Clear();
	}

	/// <summary>
	/// Looks whether textures have got other numbers, a few rows in each frame. And names those in use to the engine: it only keeps the finer
	/// levels of textures it sees used, and can't see the ones that are named by a number.
	/// </summary>
	public void Update()
	{
		_round = (_round + 1) % Rounds;
		for ( int i = _round; i < _used.Count; i += Rounds ) if ( _used[i].Texture.IsValid() ) _used[i].Texture.MarkUsed( _used[i].Size );
		for ( int i = 0; i < Math.Min( Checked, _rows.Count - 1 ); i++ )
		{
			_next = _next % (_rows.Count - 1) + 1;
			var numbers = Numbers( _next, _rows[_next][0].w );
			if ( numbers == _rows[_next][0] ) continue;
			_rows[_next][0] = numbers;
			Write( _next );
		}
	}
}
