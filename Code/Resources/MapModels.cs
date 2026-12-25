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

	/// <summary>
	/// A piece of scenery, or several that stand together as one. What has the same material becomes one mesh, in a single level of detail:
	/// the renderer keeps a list entry for every level of every mesh, and makes coarser ones by itself of a model that has only one.
	/// </summary>
	/// <param name="members">The pieces, and where in the model each of them stands.</param>
	/// <param name="fine">With the levels of detail that are only seen from close by. They hold most of a map's triangles, so pieces are first
	/// made without: the next level stands in for them.</param>
	/// <returns>What is solid, what is see-through, within how many metres it should be made again with its finest level (0 for never), and
	/// the rows of <see cref="Surfaces"/> it is made of, with how many metres of it a picture covers.</returns>
	public static async Task<(ModelBuilder Builder, ModelBuilder Clear, float Detail, (int Row, float Metres)[] Rows)?> Scenery( MarathonMount mount, (uint Tag, Transform[] Places)[] members, bool fine )
	{
		var heaps = new Dictionary<Material, Heap>();
		var rows = new Dictionary<int, float>();
		var clear = Model.Builder.WithName( $"marathon_clear_{members[0].Tag:x8}" );
		var builder = Model.Builder.WithName( $"marathon_scenery_{members[0].Tag:x8}" );
		bool any = false, anyClear = false;
		float detail = 0;
		foreach ( var (tag, places) in members )
		{
			if ( StaticMesh.Read( mount.ReadTag( tag ), mount.ReadTag ) is not { } mesh ) continue;
			var buffers = new Dictionary<uint, (byte[] Data, int Length)>();
			(byte[] Data, int Length) Read( uint header )
			{
				if ( !buffers.TryGetValue( header, out var known ) ) buffers[header] = known = header == 0xFFFFFFFF ? default : mount.BorrowTagData( header );
				return known;
			}
			try { detail = MathF.Max( detail, await Gather( mount, mesh, places, fine, Read, heaps, rows, ( made, through ) => { (through ? clear : builder).AddMesh( made ); any |= !through; anyClear |= through; } ) ); }
			finally { foreach ( var (data, _) in buffers.Values ) if ( data is not null ) System.Buffers.ArrayPool<byte>.Shared.Return( data ); }
		}
		foreach ( var (material, heap) in heaps )
		{
			if ( heap.Indices.Count > 0 )
			{
				bool through = material.GetFeature( "F_BLENDED" ) != 0;
				(through ? clear : builder).AddMesh( Make( material, heap.Vertices, heap.Indices ) );
				any |= !through;
				anyClear |= through;
			}
			heap.Return();
		}
		return any || anyClear ? (any ? builder : clear, anyClear ? clear : null, detail, rows.Select( x => (x.Key, x.Value) ).ToArray()) : null;
	}

	/// <summary>The points and triangles of one material, used again and again.</summary>
	sealed class Heap
	{
		public readonly List<MapVertex> Vertices = new();
		public readonly List<int> Indices = new();
		static readonly System.Collections.Concurrent.ConcurrentBag<Heap> _idle = new();
		/// <summary>Points of the largest that is kept.</summary>
		const int Largest = 20000;

		public static Heap Take() => _idle.TryTake( out var heap ) ? heap : new();

		public void Return()
		{
			if ( Vertices.Capacity > Largest ) return;
			Vertices.Clear();
			Indices.Clear();
			_idle.Add( this );
		}
	}

	/// <summary>From how far away in metres a piece is last seen (0 for always), and how far it reaches from its place. Null if there is nothing to see.</summary>
	/// <returns>Also whether it has glass.</returns>
	public static (float Reach, float Radius, bool Glass)? Sight( MarathonMount mount, uint tag )
	{
		if ( StaticMesh.Read( mount.ReadTag( tag ), mount.ReadTag ) is not { } mesh ) return null;
		int levels = 0;
		foreach ( var part in mesh.Parts ) if ( part.Stage == Solid ) levels |= part.Levels;
		return levels == 0 ? null : (Ends( mesh, System.Numerics.BitOperations.Log2( (uint)levels ) ), mesh.Offset.Length + mesh.Scale * 1.733f, mesh.Parts.Any( p => p.Stage == Glass ));
	}

	/// <summary>How far away in metres its last level of detail ends; 0 for never.</summary>
	static float Ends( StaticMesh mesh, int last ) => last < 7 && mesh.Distances[last] is > 0 and < 5000 ? mesh.Distances[last] : 0;

	/// <summary>See <see cref="Game.MapQuality"/>; for the map being made.</summary>
	public static float Coarse, Far;
	/// <summary>For the map being made.</summary>
	public static MapLook Look;
	/// <summary>The ground of the map being made, if it has the anomaly.</summary>
	public static RiftSurface.GroundHeights Heights;
	/// <summary>What the scenery of the map being made is made of.</summary>
	public static MapSurfaces Surfaces;

	/// <summary>A finest level that ends nearer than this, in metres, isn't made at all. The mount's own limit; about half of them end at 1 m.</summary>
	const float LeastDetail = 2;

	/// <summary>Adds a mesh to what has the same materials, once for each of its places.</summary>
	/// <param name="rift">Takes parts of the anomaly, whose points are others, and whether each is see-through.</param>
	/// <returns>Within how many metres it should be made again with its finest level; 0 for never.</returns>
	static async Task<float> Gather( MarathonMount mount, StaticMesh mesh, Transform[] places, bool fine, Func<uint, (byte[] Data, int Length)> Buffer, Dictionary<Material, Heap> heaps, Dictionary<int, float> rows, Action<Mesh, bool> rift )
	{
		var solid = mesh.Parts.Where( p => p.Stage == Solid && p.Levels != 0 ).ToArray();
		if ( solid.Length == 0 ) return 0;
		int last = Enumerable.Range( 0, 8 ).Last( i => solid.Any( p => (p.Levels >> i & 1) != 0 ) );
		// The first level that is still seen from this far away. Those before it are left out, and it is seen from right before the piece.
		int From( float least )
		{
			int level = 0;
			while ( level < last && mesh.Distances[level] < least && solid.Any( p => (p.Levels >> level + 1 & 1) != 0 ) ) level++;
			return level;
		}
		int near = From( Coarse ), level = fine ? near : Math.Max( near, From( Far ) );
		if ( !fine && level == 0 && solid.Any( p => (p.Levels & 2) != 0 ) && mesh.Parts.Any( p => p.Stage is Solid or Markings or Glass && p.Levels == 1 ) ) level = 1;
		// What only is in levels that are never made would be missing for good.
		bool Drawn( StaticMesh.Part p ) => (p.Levels >> level & 1) != 0
			|| level == near && p.Levels >> level == 0 && !solid.Any( o => o.Material == p.Material && o.Levels >> level != 0 );
		foreach ( var part in mesh.Parts.Where( p => p.Stage is Solid or Markings or Glass && p.Levels != 0 && Drawn( p ) ) )
		{
			bool overlay = part.Stage != Solid;
			float lift = part.Stage == Markings ? GearModelLoader.MarkingLift : 0;
			var (vertices, uvs, indices) = (Buffer( part.Vertices ), Buffer( part.TexCoords ), Buffer( part.IndexBuffer ));
			if ( vertices.Data is null || indices.Data is null ) continue;
			int count = vertices.Length / 16;
			bool wide = BufferHeader.Is32Bit( mount.ReadTag( part.IndexBuffer ) );
			if ( !_lists.TryTake( out var list ) ) list = new();
			var triangles = GearModelLoader.Triangles( indices.Data, wide, new GearModel.Part( part.Material, part.Primitive, part.First, part.Count, 1, 0, 0 ), indices.Length, list );
			bool wall = part.Stage == Solid && RiftSurface.IsWall( mount, part.Material );
			if ( wall || part.Stage == Glass && RiftSurface.Is( mount, part.Material ) )
			{
				if ( await Material( mount, part.Material, !wall ) is { } surface && Make( surface, triangles, count, i => RiftPoint( Vertex( mesh, vertices.Data, uvs, i, 0 ), Buffer( part.Colors ), i, wall ? Heights : null ) ) is { } made ) rift( made, !wall );
			}
			else
			{
				foreach ( var (paint, group) in mount.ByPaint( part.Material, overlay, triangles, i => TexCoord( mesh, uvs, i ) ) )
				{
					if ( await Surface( mount, part.Material, overlay, paint ) is not { Material: { } material } surface ) continue;
					if ( !heaps.TryGetValue( material, out var heap ) ) heaps[material] = heap = Heap.Take();
					int first = heap.Indices.Count;
					Add( heap, group, count, places, surface.Row, i => Vertex( mesh, vertices.Data, uvs, i, lift ) );
					if ( surface.Row > 0 ) rows[surface.Row] = MathF.Max( rows.GetValueOrDefault( surface.Row ), Covered( heap, first, group.Count ) );
				}
			}
			_lists.Add( list );
		}
		return level > near && mesh.Distances[level - 1] > LeastDetail ? mesh.Distances[level - 1] : 0;
	}

	/// <summary>How many metres a picture covers on these triangles.</summary>
	static float Covered( Heap heap, int first, int count )
	{
		double wide = 0, picture = 0;
		for ( int i = first; i + 2 < Math.Min( first + count, heap.Indices.Count ); i += 3 )
		{
			var (a, b, c) = (heap.Vertices[heap.Indices[i]], heap.Vertices[heap.Indices[i + 1]], heap.Vertices[heap.Indices[i + 2]]);
			wide += Vector3.Cross( b.Position - a.Position, c.Position - a.Position ).Length;
			var (u, v) = (b.TexCoord - a.TexCoord, c.TexCoord - a.TexCoord);
			picture += Math.Abs( u.x * v.y - u.y * v.x );
		}
		return picture > 0 ? (float)Math.Sqrt( wide / picture ) / Metre : 0;
	}

	/// <param name="row">Told by how much longer than usual the normals are; see <see cref="MapSurfaces"/>.</param>
	static void Add( Heap heap, List<int> triangles, int count, Transform[] places, int row, Func<int, MapVertex> read )
	{
		var numbers = _numbers ??= new();
		numbers.Clear();
		int first = heap.Vertices.Count, start = heap.Indices.Count;
		foreach ( int index in triangles )
		{
			if ( index < 0 || index >= count )
			{
				heap.Vertices.RemoveRange( first, heap.Vertices.Count - first );
				heap.Indices.RemoveRange( start, heap.Indices.Count - start );
				return;
			}
			if ( !numbers.TryGetValue( index, out int number ) )
			{
				numbers[index] = number = first + numbers.Count;
				heap.Vertices.Add( read( index ) );
			}
			heap.Indices.Add( number );
		}
		int points = heap.Vertices.Count - first, corners = heap.Indices.Count - start;
		// The others from the first, which is moved last.
		for ( int p = places.Length - 1; p >= 0; p-- )
		{
			var place = places[p];
			int shift = p == 0 ? 0 : heap.Vertices.Count - first;
			for ( int i = 0; i < points; i++ )
			{
				var v = heap.Vertices[first + i];
				v = new( place.Position + place.Rotation * (v.Position * place.Scale), place.Rotation * v.Normal.Normal * (1 + row), v.TexCoord );
				if ( p == 0 ) heap.Vertices[first + i] = v;
				else heap.Vertices.Add( v );
			}
			if ( p > 0 ) for ( int i = 0; i < corners; i++ ) heap.Indices.Add( heap.Indices[start + i] + shift );
		}
	}

	/// <summary>The game's waves: two layers of the same picture.</summary>
	const uint Waves = 0x80A5A818;

	/// <summary>
	/// Where the game's water shaders have their numbers: the colour looked at from above and from the side, and the height of the
	/// waves. Each shader has a table of its own length, by which it is told apart.
	/// </summary>
	static (int Steep, int Shallow, int Height) WaterColors( int registers ) => registers switch
	{
		270 => (252, 253, 264),
		282 => (264, 263, 274),
		314 => (273, 273, 87),
		315 => (256, 255, 286),
		316 => (297, 298, 87),
		319 => (285, 284, 87),
		331 => (304, 306, 86),
		_ => default,
	};

	/// <summary>A surface of water.</summary>
	public static async Task<ModelBuilder> Water( MarathonMount mount, uint tag )
	{
		var model = GearModel.Read( mount.ReadTag( tag ) );
		var builder = Model.Builder.WithName( $"marathon_water_{tag:x8}" );
		bool any = false;
		foreach ( var mesh in model.Meshes )
		{
			if ( mount.ReadTagData( mesh.VertexBuffers[0] ) is not { } vertices || mount.ReadTagData( mesh.IndexBuffer ) is not { } indices ) continue;
			bool wide = BufferHeader.Is32Bit( mount.ReadTag( mesh.IndexBuffer ) );
			foreach ( var part in mesh.Parts.Where( p => p.Stage == Glass && (p.LodMask == 0 || (p.LodMask & 1) != 0) ) )
			{
				if ( mount.ReadTag( part.Material ) is not { Length: > 0x2E8 } data ) continue;
				var numbers = new DxilMaterial( data, null, mount.ReadTagData ).Constants;
				var (steep, shallow, height) = WaterColors( numbers.Length / 4 );
				if ( steep == 0 ) (steep, shallow, height, numbers) = (0, 0, 1, [0.06f, 0.0596f, 0.054f, 0, 0.1f]);
				Vector3 Color( int register ) => new( numbers[register * 4], numbers[register * 4 + 1], numbers[register * 4 + 2] );
				await GameTask.MainThread();
				var material = Sandbox.Material.Create( $"marathon_water_{part.Material:x8}", "shaders/marathon_water.shader" );
				material.SetFeature( "F_BLENDED", 1 );
				material.Set( "Waves", mount.LoadTexture( Waves ) );
				material.Set( "Steep", Color( steep ) );
				material.Set( "Shallow", Color( shallow ) );
				material.Set( "Height", Math.Clamp( numbers[height * 4], 0.02f, 0.3f ) );
				await GameTask.WorkerThread();
				if ( Make( material, GearModelLoader.Triangles( indices, wide, part ), vertices.Length / 24, i => new MapVertex( GearModelLoader.ReadVertex( model, vertices, null, i ).Position, Vector3.Up, default ) ) is not { } made ) continue;
				builder.AddMesh( made );
				any = true;
			}
		}
		return any ? builder : null;
	}

	/// <summary>A pane of glass as it is in one of its groups of parts, or all of a model for -1.</summary>
	/// <param name="owner">The gear part that says what the model is made of.</param>
	public static async Task<ModelBuilder> Pane( MarathonMount mount, uint tag, uint owner, int group )
	{
		var (model, owned) = (GearModel.Read( mount.ReadTag( tag ) ), mount.OwnedMaterials( tag, 0, owner ));
		var builder = Model.Builder.WithName( $"marathon_glass_{tag:x8}_{group}" );
		bool any = false;
		foreach ( var mesh in model.Meshes )
		{
			if ( mount.ReadTagData( mesh.VertexBuffers[0] ) is not { } vertices || mount.ReadTagData( mesh.IndexBuffer ) is not { } indices ) continue;
			var uvs = mesh.VertexBuffers[1] == 0xFFFFFFFF ? null : mount.ReadTagData( mesh.VertexBuffers[1] );
			bool wide = BufferHeader.Is32Bit( mount.ReadTag( mesh.IndexBuffer ) );
			foreach ( var part in mesh.Parts.Where( p => p.Stage is Solid or Glass && (group < 0 || p.Group == group) && (p.LodMask == 0 || (p.LodMask & 1) != 0) ) )
			{
				if ( await Material( mount, owned.Of( part ), part.Stage == Glass ) is not { } material ) continue;
				await GameTask.MainThread();
				material.Set( "Pane", part.Stage == Glass ? 1f : 0f );
				await GameTask.WorkerThread();
				if ( Make( material, GearModelLoader.Triangles( indices, wide, part ), vertices.Length / 24, i =>
				{
					var v = GearModelLoader.ReadVertex( model, vertices, uvs, i );
					return new MapVertex( v.Position, v.Normal, v.TexCoord );
				} ) is not { } made ) continue;
				builder.AddMesh( made );
				any = true;
			}
		}
		return any ? builder : null;
	}

	/// <summary>One of the plants of a patch, with its levels of detail and an empty one beyond the last.</summary>
	/// <param name="first">The finest level to make, of three.</param>
	/// <param name="end">How far away in metres it is last seen.</param>
	public static async Task<ModelBuilder> Plant( MarathonMount mount, uint tag, int variant, PlantPatch.Plant plant, int first, float end )
	{
		var model = GearModel.Read( mount.ReadTag( tag ) );
		var builder = Model.Builder.WithName( $"marathon_plant_{tag:x8}_{variant}" );
		int levels = 0;
		for ( int level = Math.Min( first, model.Meshes.Count - 1 ); level < model.Meshes.Count; level++ )
		{
			float from = levels == 0 ? 0 : level == 1 ? plant.Near : plant.Middle;
			if ( levels > 0 && from >= end ) break;
			var mesh = model.Meshes[level];
			if ( mount.ReadTag( mesh.VertexBuffers[0] ) is not { } header || BufferHeader.VertexStride( header ) != PlantPatch.VertexSize || mount.ReadTagData( mesh.VertexBuffers[0] ) is not { } vertices || mount.ReadTagData( mesh.IndexBuffer ) is not { } indices ) return null;
			bool wide = BufferHeader.Is32Bit( mount.ReadTag( mesh.IndexBuffer ) ), any = false;
			foreach ( var part in mesh.Parts.Where( p => p.Stage == Solid && p.Group == variant ) )
			{
				if ( await Material( mount, part.Material ) is not { } material ) continue;
				if ( Make( material, GearModelLoader.Triangles( indices, wide, part ), vertices.Length / PlantPatch.VertexSize, i =>
				{
					var (at, normal, uv) = PlantPatch.Vertex( model, vertices, i );
					return new MapVertex( at * Metre, normal, uv );
				} ) is not { } made ) continue;
				builder.AddMesh( made, levels );
				any = true;
			}
			if ( !any ) continue;
			if ( levels > 0 ) builder.WithLodDistance( levels, from * PerMetre );
			levels++;
		}
		if ( levels == 0 ) return null;
		builder.WithLodDistance( levels, end * PerMetre );
		return builder;
	}

	/// <summary>A material, worked out on a worker thread and created on the main one; everyone else who needs it waits for the same.</summary>
	static Task<Material> Material( MarathonMount mount, uint hash, bool blended = false, int paint = 0 )
	{
		lock ( mount.MapMaterials )
			return mount.MapMaterials.TryGetValue( (hash, paint), out var known ) ? known : mount.MapMaterials[(hash, paint)] = Make( mount, hash, blended, paint );
	}

	static async Task<Material> Make( MarathonMount mount, uint hash, bool blended, int paint )
	{
		if ( !blended && RiftSurface.IsWall( mount, hash ) ) return await OnMain( () => RiftSurface.Wall( mount, hash, Look ) );
		if ( blended && RiftSurface.Is( mount, hash ) ) return await OnMain( () => RiftSurface.Build( mount, hash, Look ) );
		bool rough = await GameTask.RunInThreadAsync( () => mount.Prepare( hash, blended, paint, true ) );
		var material = await OnMain( () => mount.Material( hash, blended, paint ) );
		material?.Set( "NoTangents", 1f );
		if ( rough && material is not null ) mount.RoughMaterials.Enqueue( (hash, blended, paint, bake => { if ( material.IsValid() ) MaterialBuilder.Apply( mount, material, bake ); }) );
		return material;
	}

	/// <summary>The same for scenery, whose plain materials are rows of <see cref="Surfaces"/>.</summary>
	static Task<MapSurfaces.Surface> Surface( MarathonMount mount, uint hash, bool overlay, int paint )
	{
		var surfaces = Surfaces;
		return surfaces.Of( (hash, overlay, paint), Make );
		async Task<MapSurfaces.Surface> Make()
		{
			if ( !overlay )
			{
				var bake = await GameTask.RunInThreadAsync( () => MaterialBake.Of( mount, hash, GearModelLoader.MaterialTextures( mount, hash ), false, paint, null, true, true ) );
				if ( MapSurfaces.Fits( bake ) )
				{
					var textures = await Load( mount, bake );
					if ( await OnMain( () => surfaces.Add( mount, bake ) ) is not { } row ) return new( await Material( mount, hash, overlay, paint ), 0 );
					Array.Clear( textures );
					if ( bake.Rough ) mount.RoughMaterials.Enqueue( (hash, false, paint, better => surfaces.Set( mount, row.Row, better )) );
					return row;
				}
			}
			return new( await Material( mount, hash, overlay, paint ), 0 );
		}
	}

	/// <summary>Loads the textures of a bake one by one, so that what uses it finds them made for as long as the result is held.</summary>
	static async Task<Texture[]> Load( MarathonMount mount, MaterialBake bake )
	{
		var loaded = new List<Texture>();
		if ( bake.ColorFile is null ) loaded.Add( await OnMain( () => mount.LoadTexture( bake.Color ) ) );
		if ( bake.NormalFile is null ) loaded.Add( await OnMain( () => mount.LoadTexture( bake.Normal ) ) );
		if ( bake.SurfaceFile is null ) loaded.Add( await OnMain( () => mount.LoadTexture( bake.Surface ) ) );
		return [.. loaded];
	}

	/// <summary>Makes a material, a model or a texture on the main thread, in a frame that has time left for it: each takes a millisecond or so, and a new corner of a map brings dozens at once.</summary>
	internal static async Task<T> OnMain<T>( Func<T> make )
	{
		await GameTask.MainThread();
		while ( !Hurry && _frame == Time.Now && _spent > Budget ) await GameTask.Yield();
		if ( _frame != Time.Now ) (_frame, _spent) = (Time.Now, 0);
		var clock = System.Diagnostics.Stopwatch.StartNew();
		var made = make();
		_spent += clock.Elapsed.TotalMilliseconds;
		return made;
	}

	/// <summary>While a map loads, nothing waits for the sake of a smooth picture.</summary>
	public static bool Hurry;
	/// <summary>Milliseconds a frame for making materials.</summary>
	const double Budget = 1.5;
	static float _frame;
	static double _spent;

	/// <summary>Works out one of the rough materials properly, and hands over what puts it to use on the main thread. False when there are none left.</summary>
	public static async Task<bool> Refine( MarathonMount mount, Action<Action> done )
	{
		if ( !mount.RoughMaterials.TryDequeue( out var rough ) ) return false;
		var bake = await GameTask.RunInThreadAsync( () => MaterialBake.Of( mount, rough.Hash, GearModelLoader.MaterialTextures( mount, rough.Hash ), rough.Blended, rough.Paint, fine: true ) );
		if ( bake is not { Hidden: false } ) return true;
		var textures = await Load( mount, bake );
		done( () => { rough.Apply( bake ); Array.Clear( textures ); } );
		return true;
	}

	static Vector2 TexCoord( StaticMesh mesh, (byte[] Data, int Length) uvs, int i ) => uvs.Data is null || i * 4 + 4 > uvs.Length ? default
		: new Vector2( BitConverter.ToInt16( uvs.Data, i * 4 ), BitConverter.ToInt16( uvs.Data, i * 4 + 2 ) ) / 32767f * mesh.UvScale + mesh.UvOffset;

	/// <summary>16 bytes: a position, then a rotation whose X axis is the normal and Y axis the tangent.</summary>
	static MapVertex Vertex( StaticMesh mesh, byte[] vertices, (byte[] Data, int Length) uvs, int i, float lift )
	{
		float S( int c ) => BitConverter.ToInt16( vertices, i * 16 + c * 2 ) / 32767f;
		var frame = new Rotation( S( 4 ), S( 5 ), S( 6 ), S( 7 ) ).Normal;
		return new MapVertex( (new Vector3( S( 0 ), S( 1 ), S( 2 ) ) * mesh.Scale + mesh.Offset) * Metre + frame * Vector3.Forward * lift, frame * Vector3.Forward, TexCoord( mesh, uvs, i ) );
	}

	/// <summary>Where the list of colours ends, nothing has faded.</summary>
	static RiftVertex RiftPoint( MapVertex v, (byte[] Data, int Length) colors, int i, RiftSurface.GroundHeights heights ) => new( v.Position, v.Normal, v.TexCoord,
		colors.Data is null || i * 4 >= colors.Length ? 0 : colors.Data[i * 4] / 255f, heights?.Above( v.Position / Metre ) ?? 0 );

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
	/// <param name="level">Level of detail, 0 the finest; the last there is if it has fewer.</param>
	public static async Task<ModelBuilder> Ground( MarathonMount mount, uint tag, BlendMaps blends, int level )
	{
		var tile = TerrainTile.Read( mount.ReadTag( tag ) );
		var (vertices, normals, indices) = (mount.ReadTagData( tile.Vertices ), mount.ReadTagData( tile.Normals ), mount.ReadTagData( tile.Indices ));
		if ( vertices is null || normals is null || indices is null ) return null;
		bool wide = BufferHeader.Is32Bit( mount.ReadTag( tile.Indices ) );

		MapVertex Vertex( int i, int group )
		{
			float S( int c ) => BitConverter.ToInt16( normals, i * 12 + c * 2 ) / 32767f;
			float H( int c ) => (float)BitConverter.ToHalf( normals, i * 12 + 8 + c * 2 );
			var normal = new Vector3( S( 0 ), S( 1 ), S( 2 ) ).Normal;
			var (map, uv) = group < tile.Groups.Count ? tile.Groups[group] : default;
			return new MapVertex( tile.Position( vertices, i ) * Metre, normal,
				blends.Place( map, new Vector2( H( 0 ) * uv.x + uv.z, H( 1 ) * uv.y + uv.w ) ) );
		}

		var builder = Model.Builder.WithName( $"marathon_ground_{tag:x8}" );
		bool any = false;
		// A group without this level keeps its last.
		int LevelOf( TerrainTile.Part p ) => Math.Min( level, tile.Parts.Where( x => x.Group == p.Group ).Max( x => x.Level ) );
		foreach ( var part in tile.Parts.Where( p => p.Level == LevelOf( p ) ).GroupBy( p => (p.Material, p.Group) ) )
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
		if ( bake is null ) return null;
		// One by one: the material finds them made.
		var textures = new List<Texture>();
		foreach ( uint texture in bake.Layers.SelectMany( x => new[] { x.Color, x.Normal } ).Distinct() ) textures.Add( await OnMain( () => mount.LoadTexture( texture ) ) );
		var material = await OnMain( () => bake.Build( mount, hash, blends.Texture ) );
		return material;
	}

	/// <summary>Lists of triangles to use again.</summary>
	static readonly System.Collections.Concurrent.ConcurrentBag<List<int>> _lists = new();

	/// <summary>What <see cref="Make{T}"/> works in, kept by each thread for the next mesh.</summary>
	[ThreadStatic] static Dictionary<int, int> _numbers;
	[ThreadStatic] static List<int> _indices;

	static class Kept<T> { [ThreadStatic] public static List<T> Vertices; }

	/// <summary>A mesh of just the vertices its triangles use.</summary>
	static Mesh Make<T>( Material material, List<int> triangles, int count, Func<int, T> read ) where T : unmanaged, IMapVertex
	{
		var remap = _numbers ??= new();
		var vertices = Kept<T>.Vertices ??= new();
		var indices = _indices ??= new();
		remap.Clear();
		vertices.Clear();
		indices.Clear();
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
		return indices.Count == 0 ? null : Make( material, vertices, indices );
	}

	static Mesh Make<T>( Material material, List<T> vertices, List<int> indices ) where T : unmanaged, IMapVertex
	{
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		var bounds = BBox.FromPositionAndSize( vertices[0].At );
		foreach ( var v in vertices ) bounds = bounds.AddPoint( v.At );
		// Nothing is drawn of a mesh whose bounds are perfectly flat.
		if ( bounds.Size.z < 1 ) bounds = bounds.Grow( 4 );
		mesh.Bounds = bounds;
		return mesh;
	}
}

internal interface IMapVertex { Vector3 At { get; } }

/// <summary>A point of a map's meshes. Without tangents, which marathon.shader works out itself: the engine keeps every mesh in memory twice.</summary>
public struct MapVertex( Vector3 position, Vector3 normal, Vector2 texcoord ) : IMapVertex
{
	readonly Vector3 IMapVertex.At => Position;

	[VertexLayout.Position]
	public Vector3 Position = position;

	[VertexLayout.Normal]
	public Vector3 Normal = normal;

	[VertexLayout.TexCoord]
	public Vector2 TexCoord = texcoord;
}
