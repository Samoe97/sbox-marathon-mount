using Marathon.Formats;

namespace Marathon;

/// <summary>Turns the pieces of a map into s&amp;box models, on worker threads. Several can be made at once, but
/// the engine's list of resources only takes additions from the main thread, so the last step is left to that.</summary>
internal static class MapModels
{
	public const float Metre = 39.37f;

	/// <summary>Render stages; see GearModel.</summary>
	const int Solid = 0, Markings = 2, Glass = 8;

	/// <summary>
	/// s&amp;box picks a level of detail by 50 over the width in pixels of a ball one unit across. This is that number
	/// for a metre away, on a screen 1920 pixels wide with a view of 90 degrees.
	/// </summary>
	const float PerMetre = 100 * Metre / 1920;

	/// <summary>A piece of scenery. Beyond its last level of detail comes an empty one, so the graphics card hides it by itself.</summary>
	/// <returns>The piece, and how far away in metres it is last seen: 0 for always.</returns>
	public static async Task<(ModelBuilder Builder, float Reach)?> Scenery( MarathonMount mount, uint tag )
	{
		var mesh = StaticMesh.Read( mount.ReadTag( tag ), mount.ReadTag );
		if ( mesh is null ) return null;

		var buffers = new Dictionary<uint, byte[]>();
		byte[] Buffer( uint header ) => buffers.TryGetValue( header, out var known ) ? known : buffers[header] = header == 0xFFFFFFFF ? null : mount.ReadTagData( header );

		var solid = mesh.Parts.Where( p => p.Stage == Solid && p.Levels != 0 ).ToArray();
		if ( solid.Length == 0 ) return null;
		int last = Enumerable.Range( 0, 8 ).Last( i => solid.Any( p => (p.Levels >> i & 1) != 0 ) );
		var builder = Model.Builder.WithName( $"marathon_scenery_{tag:x8}" );
		bool any = false;
		foreach ( var part in mesh.Parts.Where( p => p.Stage is Solid or Markings or Glass && p.Levels != 0 ) )
		{
			bool overlay = part.Stage != Solid;
			float lift = part.Stage == Markings ? GearModelLoader.MarkingLift : 0;
			var (vertices, uvs, indices) = (Buffer( part.Vertices ), Buffer( part.TexCoords ), Buffer( part.IndexBuffer ));
			if ( vertices is null || indices is null ) continue;
			bool wide = BufferHeader.Is32Bit( mount.ReadTag( part.IndexBuffer ) );
			var triangles = GearModelLoader.Triangles( indices, wide, new GearModel.Part( part.Material, part.Primitive, part.First, part.Count, 1, 0, 0 ) );
			foreach ( var (paint, group) in mount.ByPaint( part.Material, overlay, triangles, i => TexCoord( mesh, uvs, i ) ) )
			{
				if ( await Material( mount, part.Material, overlay, paint ) is not { } material ) continue;
				if ( Make( material, group, vertices.Length / 16, i => Vertex( mesh, vertices, uvs, i, lift ) ) is not { } made ) continue;
				for ( int level = 0; level <= last; level++ ) if ( (part.Levels >> level & 1) != 0 ) builder.AddMesh( made, level );
				any = true;
			}
		}
		if ( !any ) return null;
		for ( int level = 1; level <= last; level++ ) builder.WithLodDistance( level, mesh.Distances[level - 1] * PerMetre );
		bool ends = last < 7 && mesh.Distances[last] is > 0 and < 5000;
		if ( ends ) builder.WithLodDistance( last + 1, mesh.Distances[last] * PerMetre );
		return (builder, ends ? mesh.Distances[last] : 0);
	}

	/// <summary>A material, worked out on a worker thread and created on the main one; everyone else who needs it waits for the same.</summary>
	static Task<Material> Material( MarathonMount mount, uint hash, bool blended = false, int paint = 0 )
	{
		lock ( mount.MapMaterials )
			return mount.MapMaterials.TryGetValue( (hash, paint), out var known ) ? known : mount.MapMaterials[(hash, paint)] = Make( mount, hash, blended, paint );
	}

	static async Task<Material> Make( MarathonMount mount, uint hash, bool blended, int paint )
	{
		bool rough = await GameTask.RunInThreadAsync( () => mount.Prepare( hash, blended, paint, true ) );
		await GameTask.MainThread();
		var material = mount.Material( hash, blended, paint );
		if ( rough && material is not null ) mount.RoughMaterials.Enqueue( (hash, blended, paint, material) );
		return material;
	}

	/// <summary>Makes one of the rough materials properly. False when there are none left.</summary>
	public static async Task<bool> Refine( MarathonMount mount )
	{
		if ( !mount.RoughMaterials.TryDequeue( out var rough ) ) return false;
		var bake = await GameTask.RunInThreadAsync( () => MaterialBake.Of( mount, rough.Hash, GearModelLoader.MaterialTextures( mount, rough.Hash ), rough.Blended, rough.Paint, fine: true ) );
		await GameTask.MainThread();
		if ( bake is { Hidden: false } && rough.Material.IsValid() ) MaterialBuilder.Apply( mount, rough.Material, bake );
		return true;
	}

	static Vector2 TexCoord( StaticMesh mesh, byte[] uvs, int i ) => uvs is null || i * 4 + 4 > uvs.Length ? default
		: new Vector2( BitConverter.ToInt16( uvs, i * 4 ), BitConverter.ToInt16( uvs, i * 4 + 2 ) ) / 32767f * mesh.UvScale + mesh.UvOffset;

	/// <summary>16 bytes: a position, then a rotation whose X axis is the normal and Y axis the tangent.</summary>
	static GearVertex Vertex( StaticMesh mesh, byte[] vertices, byte[] uvs, int i, float lift )
	{
		float S( int c ) => BitConverter.ToInt16( vertices, i * 16 + c * 2 ) / 32767f;
		var frame = new Rotation( S( 4 ), S( 5 ), S( 6 ), S( 7 ) ).Normal;
		return new GearVertex( (new Vector3( S( 0 ), S( 1 ), S( 2 ) ) * mesh.Scale + mesh.Offset) * Metre + frame * Vector3.Forward * lift, frame * Vector3.Forward, new Vector4( frame * Vector3.Left, 1 ), TexCoord( mesh, uvs, i ) );
	}

	/// <summary>The blend maps of every tile of ground in one texture, and where in it each is.</summary>
	public sealed class BlendMaps
	{
		const int Side = 64;
		public Texture Texture;
		readonly Dictionary<uint, int> _numbers = new();
		readonly List<byte[]> _pictures = new();
		int _row = 1;

		public static BlendMaps Read( MarathonMount mount, IEnumerable<uint> tiles )
		{
			var maps = new BlendMaps();
			foreach ( uint tag in tiles )
				foreach ( var (map, _) in TerrainTile.Read( mount.ReadTag( tag ) ).Groups )
					if ( !maps._numbers.ContainsKey( map ) && mount.TextureInfo( map ) is { Format: 28, Width: Side, Height: Side } && mount.ReadTagData( map ) is { Length: >= Side * Side * 4 } picture )
					{
						maps._numbers[map] = maps._pictures.Count;
						maps._pictures.Add( picture );
					}
			maps._row = Math.Max( 1, (int)MathF.Ceiling( MathF.Sqrt( maps._pictures.Count ) ) );
			return maps;
		}

		/// <summary>Only on the main thread.</summary>
		public void Create()
		{
			int width = _row * Side;
			var all = new byte[width * width * 4];
			for ( int i = 0; i < _pictures.Count; i++ )
				for ( int y = 0; y < Side; y++ )
					Array.Copy( _pictures[i], y * Side * 4, all, ((i / _row * Side + y) * width + i % _row * Side) * 4, Side * 4 );
			Texture = Sandbox.Texture.Create( width, width, ImageFormat.RGBA8888 ).WithData( all ).Finish();
			_pictures.Clear();
		}

		public Vector2 Place( uint map, Vector2 uv ) => _numbers.TryGetValue( map, out int i ) ? (new Vector2( i % _row, i / _row ) + new Vector2( Math.Clamp( uv.x, 0, 1 ), Math.Clamp( uv.y, 0, 1 ) )) / _row : default;
	}

	/// <summary>One tile of ground.</summary>
	public static async Task<ModelBuilder> Ground( MarathonMount mount, uint tag, BlendMaps blends )
	{
		var tile = TerrainTile.Read( mount.ReadTag( tag ) );
		var (vertices, normals, indices) = (mount.ReadTagData( tile.Vertices ), mount.ReadTagData( tile.Normals ), mount.ReadTagData( tile.Indices ));
		if ( vertices is null || normals is null || indices is null ) return null;
		bool wide = BufferHeader.Is32Bit( mount.ReadTag( tile.Indices ) );

		GearVertex Vertex( int i, int group )
		{
			float S( int c ) => BitConverter.ToInt16( normals, i * 12 + c * 2 ) / 32767f;
			float H( int c ) => (float)BitConverter.ToHalf( normals, i * 12 + 8 + c * 2 );
			var normal = new Vector3( S( 0 ), S( 1 ), S( 2 ) ).Normal;
			var (map, uv) = group < tile.Groups.Count ? tile.Groups[group] : default;
			return new GearVertex( tile.Position( vertices, i ) * Metre, normal, new Vector4( Vector3.Cross( Vector3.Left, normal ).Normal, 1 ),
				blends.Place( map, new Vector2( H( 0 ) * uv.x + uv.z, H( 1 ) * uv.y + uv.w ) ) );
		}

		var builder = Model.Builder.WithName( $"marathon_ground_{tag:x8}" );
		bool any = false;
		foreach ( var part in tile.Parts.Where( p => p.Level == 0 ).GroupBy( p => (p.Material, p.Group) ) )
		{
			var triangles = part.SelectMany( p => GearModelLoader.Triangles( indices, wide, new GearModel.Part( p.Material, 5, p.First, p.Count, 1, 0, 0 ) ) ).ToList();
			Task<Material> making;
			lock ( mount.MapMaterials )
				if ( !mount.MapMaterials.TryGetValue( (part.Key.Material, Soil), out making ) ) mount.MapMaterials[(part.Key.Material, Soil)] = making = MakeGround( mount, part.Key.Material, blends );
			if ( await making is not { } material || Make( material, triangles, Math.Min( vertices.Length / 8, normals.Length / 12 ), i => Vertex( i, part.Key.Group ) ) is not { } made ) continue;
			builder.AddMesh( made );
			any = true;
		}
		return any ? builder : null;
	}

	/// <summary>Stands for the paint of a material of the ground.</summary>
	const int Soil = -1;

	static async Task<Material> MakeGround( MarathonMount mount, uint hash, BlendMaps blends )
	{
		var bake = await GameTask.RunInThreadAsync( () =>
		{
			try { return GroundBake.Make( mount, hash ); }
			catch ( Exception e ) { Log.Info( $"Marathon: ground {hash:x8} couldn't be run: {e.Message}" ); return null; }
		} );
		await GameTask.MainThread();
		return bake?.Build( mount, hash, blends.Texture );
	}

	/// <summary>A mesh of just the vertices its triangles use.</summary>
	static Mesh Make( Material material, List<int> triangles, int count, Func<int, GearVertex> read )
	{
		var remap = new Dictionary<int, int>();
		var vertices = new List<GearVertex>();
		var indices = new List<int>( triangles.Count );
		foreach ( int index in triangles )
		{
			if ( index < 0 || index >= count ) return null;
			if ( !remap.TryGetValue( index, out int local ) )
			{
				remap[index] = local = vertices.Count;
				vertices.Add( read( index ) );
			}
			indices.Add( local );
		}
		if ( indices.Count == 0 ) return null;
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = BBox.FromPoints( vertices.Select( v => v.Position ) );
		return mesh;
	}
}
