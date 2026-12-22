using System.Collections.Concurrent;
using System.Threading;
using Marathon.Formats;

namespace Marathon.Game;

/// <summary>
/// One of Marathon's maps, read from the player's own packages while the scene runs: every client builds its own.
/// What can be walked on is made before the scene starts; what can be seen follows, nearest first.
/// </summary>
[Title( "Marathon Map" ), Category( "Marathon" ), Icon( "map" )]
public sealed class MarathonMap : Component
{
	const float Metre = MapModels.Metre;
	const int Workers = 24;
	/// <summary>Fewer, as the player is already walking around.</summary>
	const int Refiners = 4;

	/// <summary>Which map, as named in the map picker.</summary>
	[Property] public string Map { get; set; }

	/// <summary>One mesh with all its places, and how far from them it can be seen; 0 for everywhere.</summary>
	readonly record struct Piece( SceneObject Object, Vector3[] Places, float Reach );
	readonly List<Piece> _pieces = new();
	MapSolids _solids;
	readonly ConcurrentQueue<Action> _ready = new();
	CancellationTokenSource _stop;

	/// <summary>Pieces still to be made, for tests.</summary>
	internal int Waiting;
	internal int Pieces => _pieces.Count;
	internal int Shown => _pieces.Count( p => p.Object.RenderingEnabled );
	internal string Report = "";

	protected override async Task OnLoad()
	{
		if ( MapKind.Of( Map ) is not { } kind || MarathonMount.Current is not { } mount ) return;
		_stop = new();
		var token = _stop.Token;
		LoadingScreen.Title = $"Loading {kind.Title}";

		var clock = System.Diagnostics.Stopwatch.StartNew();
		var layout = await GameTask.RunInThreadAsync( () => MapLayout.Read( mount, kind.Tag ) );
		if ( token.IsCancellationRequested || !this.IsValid() ) return;
		Report = $"read in {clock.ElapsedMilliseconds} ms; ";

		LoadingScreen.Title = $"Loading {kind.Title}: ground";
		_solids = await GameTask.RunInThreadAsync( () => MapSolids.Read( mount, layout ) );
		if ( token.IsCancellationRequested || !this.IsValid() ) return;
		await _solids.Around( this, Scene.GetAllComponents<SpawnPoint>().Select( x => x.WorldPosition ).ToArray(), token, 18 );
		Report += $"ground by {clock.ElapsedMilliseconds} ms; ";
		_ = Follow( token );
		_ = Navigate( _solids, token );
		_lamps = layout.Lamps.Where( l => l.Reach > 0.3f ).Select( l => new Light { Lamp = l } ).ToArray();
		_ = Draw( mount, layout, token );
	}

	/// <summary>Makes the models on worker threads. The main thread puts them in the world, a few each frame.</summary>
	async Task Draw( MarathonMount mount, MapLayout layout, CancellationToken token )
	{
		var clock = System.Diagnostics.Stopwatch.StartNew();
		var spawn = Scene.GetAllComponents<SpawnPoint>().FirstOrDefault()?.WorldPosition / Metre ?? Vector3.Zero;
		var blends = await GameTask.RunInThreadAsync( () => MapModels.BlendMaps.Read( mount, layout.Ground ) );
		await GameTask.MainThread();
		if ( token.IsCancellationRequested ) return;
		blends.Create();
		var jobs = layout.Ground.Select( tile => (Near: 0f, Run: (Func<Task>)(() => Ground( mount, tile, blends ))) )
			.Concat( layout.Scenery.Select( x => (x.Value.Min( p => p.Position.Distance( spawn ) ), (Func<Task>)(() => Scenery( mount, x.Key, x.Value ))) ) )
			.OrderBy( x => x.Item1 ).Select( x => x.Item2 ).ToArray();
		Waiting = jobs.Length;
		int next = -1;
		async Task Work()
		{
			await GameTask.WorkerThread();
			for ( int i = Interlocked.Increment( ref next ); i < jobs.Length && !token.IsCancellationRequested; i = Interlocked.Increment( ref next ) )
			{
				try { await jobs[i](); }
				catch ( Exception e ) { Log.Warning( $"Marathon: map piece: {e}" ); }
				Interlocked.Decrement( ref Waiting );
			}
		}
		await GameTask.WhenAll( Enumerable.Range( 0, Workers ).Select( _ => Work() ) );
		Report += $"all {jobs.Length} pieces after {clock.ElapsedMilliseconds} ms; ";
		int rough = mount.RoughMaterials.Count;
		async Task Refine() { while ( !token.IsCancellationRequested && await MapModels.Refine( mount ) ) { } }
		await GameTask.WhenAll( Enumerable.Range( 0, Refiners ).Select( _ => Refine() ) );
		Report += $"{rough} materials refined by {clock.ElapsedMilliseconds} ms; ";
	}

	async Task Ground( MarathonMount mount, uint tag, MapModels.BlendMaps blends )
	{
		if ( await MapModels.Ground( mount, tag, blends ) is not { } builder ) return;
		_ready.Enqueue( () =>
		{
			Add( new SceneObject( Scene.SceneWorld, MarathonMount.Holding( builder.Create() ), global::Transform.Zero ), [], 0, true );
		} );
	}

	async Task Scenery( MarathonMount mount, uint tag, List<StaticScenery.Place> places )
	{
		if ( await MapModels.Scenery( mount, tag ) is not { } made ) return;
		var transforms = places.Select( p => new Transform( p.Position * Metre, p.Rotation.Normal, p.Scale ) ).ToArray();
		_ready.Enqueue( () =>
		{
			var model = MarathonMount.Holding( made.Builder.Create() );
			var instances = new SceneModelInstances( Scene.SceneWorld, model );
			instances.SetInstances( transforms );
			float radius = model.Bounds.Size.Length / 2 * transforms.Max( t => t.Scale.x );
			Add( instances, transforms.Select( t => t.Position ).ToArray(), made.Reach == 0 ? 0 : made.Reach * Metre + radius, radius > Shadowed );
		} );
	}

	/// <summary>Pieces with a smaller radius than this cast no shadow. Ours, for speed.</summary>
	const float Shadowed = 0.8f * Metre;

	void Add( SceneObject made, Vector3[] places, float reach, bool shadow )
	{
		made.Tags.Add( "world" );
		made.Flags.CastShadows = shadow;
		made.RenderingEnabled = false;
		_pieces.Add( new( made, places, reach ) );
	}

	/// <summary>How far the camera goes before pieces are switched again, and how much farther than they can be seen they are on.</summary>
	const float Step = 40 * Metre, Margin = 60 * Metre;
	Vector3 _eye;
	int _shown;
	RealTimeUntil _next;

	/// <summary>
	/// Switches on what is within reach of the camera and the rest off, which saves its video memory. The graphics card
	/// hides each copy at its own distance. Whenever anything is switched the engine goes over everything that is on,
	/// which takes a good part of a frame or more, so it is done seldom and all at once.
	/// </summary>
	void Show( CameraComponent camera )
	{
		var eye = camera.WorldPosition;
		if ( eye.DistanceSquared( _eye ) < Step * Step && (_shown == _pieces.Count || !_next && (Waiting > 0 || !_ready.IsEmpty)) ) return;
		_eye = eye;
		_shown = _pieces.Count;
		_next = 1.5f;
		// Levels of detail go by size on screen.
		float wide = Math.Clamp( Screen.Width / 1920 / MathF.Tan( MathX.DegreeToRadian( Math.Clamp( camera.FieldOfView, 60, 120 ) / 2 ) ), 1, 2.5f );
		foreach ( var piece in _pieces )
		{
			bool on = piece.Reach == 0;
			float reach = piece.Reach * wide + Margin;
			for ( int i = 0; i < piece.Places.Length && !on; i++ ) on = piece.Places[i].DistanceSquared( eye ) < reach * reach;
			if ( piece.Object.RenderingEnabled != on ) piece.Object.RenderingEnabled = on;
		}
	}

	/// <summary>Keeps what is around every player and enemy solid.</summary>
	async Task Follow( CancellationToken token )
	{
		while ( !token.IsCancellationRequested && this.IsValid() )
		{
			var near = Scene.GetAllComponents<PlayerController>().Select( x => x.WorldPosition ).Concat( Scene.GetAllComponents<NavMeshAgent>().Select( x => x.WorldPosition ) ).ToList();
			if ( Scene.Camera is { } camera ) near.Add( camera.WorldPosition );
			if ( _solids is not { } solids ) return;
			await solids.Around( this, near, token );
			await GameTask.DelayRealtime( 100 );
		}
	}

	/// <summary>How far around players and enemies the navigation mesh takes in what stands on the ground.</summary>
	const float Walked = 60 * Metre;

	/// <summary>
	/// Keeps the navigation mesh up with the collision. The engine measures the world before the map is there and doesn't
	/// look again by itself, so the ground is built once here, and each square after it has become solid near someone.
	/// </summary>
	async Task Navigate( MapSolids solids, CancellationToken token )
	{
		if ( Scene.NavMesh is not { IsEnabled: true } nav ) return;
		while ( nav.IsGenerating && !token.IsCancellationRequested ) await GameTask.DelayRealtime( 100 );
		if ( token.IsCancellationRequested || !this.IsValid() || solids.Bounds is not { } bounds ) return;
		nav.CustomBounds = true;
		nav.Bounds = bounds;
		await nav.Generate( Scene.PhysicsWorld );
		while ( !token.IsCancellationRequested && this.IsValid() )
		{
			var near = Scene.GetAllComponents<PlayerController>().Select( x => x.WorldPosition ).Concat( Scene.GetAllComponents<NavMeshAgent>().Select( x => x.WorldPosition ) ).ToArray();
			foreach ( var square in solids.TakeNew( near, Walked, 12 ) )
				nav.RequestTilesGeneration( new BBox( square.Mins.WithZ( bounds.Mins.z ), square.Maxs.WithZ( bounds.Maxs.z ) ) );
			await GameTask.DelayRealtime( 250 );
		}
	}

	/// <summary>A lamp, and its light while it is lit.</summary>
	sealed class Light
	{
		public MapLamps.Lamp Lamp;
		public SceneLight Object;
		public float Away, Share;
	}

	Light[] _lamps = [];
	const int MostLamps = 120;
	const float LampRange = 45;
	RealTimeUntil _lampsNext;

	/// <summary>Lights the lamps nearest the camera. They come up and go out gradually at the edge of its range.</summary>
	void LightLamps( Vector3 eye )
	{
		if ( !_lampsNext ) return;
		_lampsNext = 0.1f;
		eye /= Metre;
		foreach ( var light in _lamps ) light.Away = light.Lamp.Position.Distance( eye ) - light.Lamp.Reach;
		var near = _lamps.Where( x => x.Away < LampRange ).OrderBy( x => x.Away ).Take( MostLamps ).ToHashSet();
		float edge = near.Count == MostLamps ? near.Max( x => x.Away ) : LampRange;
		foreach ( var light in _lamps )
		{
			if ( !near.Contains( light ) )
			{
				light.Object?.Delete();
				light.Object = null;
				continue;
			}
			var lamp = light.Lamp;
			if ( light.Object is null )
			{
				var at = lamp.Position * Metre;
				light.Object = lamp.Cone < 0 ? new ScenePointLight( Scene.SceneWorld, at, lamp.Reach * Metre, Color.Black )
					: new SceneSpotLight( Scene.SceneWorld, at, Color.Black ) { Radius = lamp.Reach * Metre, ConeInner = 5, ConeOuter = Math.Clamp( MathF.Acos( lamp.Cone ).RadianToDegree(), 10, 85 ), Rotation = Rotation.LookAt( lamp.Rotation * Vector3.Left ) };
				light.Object.ShadowsEnabled = false;
				light.Object.QuadraticAttenuation = 1;
				light.Share = 0;
			}
			// Any change to a light costs the engine time, so it goes in steps.
			float share = MathF.Ceiling( Math.Clamp( (edge - light.Away) / 6, 0, 1 ) * 4 ) / 4;
			if ( share == light.Share ) continue;
			light.Share = share;
			// The game's lamps span five hundredfold in strength, under an exposure that adapts.
			var c = lamp.Color;
			float strength = MathF.Max( c.x, MathF.Max( c.y, c.z ) );
			c *= LampStrength * MathF.Pow( strength, 0.6f ) / strength * share;
			light.Object.LightColor = new Color( c.x, c.y, c.z );
		}
	}

	const float LampStrength = 0.5f;

	protected override void OnUpdate()
	{
		if ( Application.IsDedicatedServer ) { _ready.Clear(); return; }
		var clock = System.Diagnostics.Stopwatch.StartNew();
		while ( clock.Elapsed.TotalMilliseconds < 6 && _ready.TryDequeue( out var add ) ) add();

		if ( Scene.Camera is not { } camera ) return;
		LightLamps( camera.WorldPosition );
		Show( camera );
	}

	protected override void OnDestroy()
	{
		_stop?.Cancel();
		if ( MarathonMount.Current is { } mount )
		{
			lock ( mount.MapMaterials ) mount.MapMaterials.Clear();
			mount.RoughMaterials.Clear();
		}
		_ready.Clear();
		foreach ( var piece in _pieces ) piece.Object?.Delete();
		_pieces.Clear();
		foreach ( var light in _lamps ) light.Object?.Delete();
		_lamps = [];
		_solids = null;
	}
}

/// <summary>What a map holds, gathered from its tables.</summary>
internal sealed class MapLayout
{
	/// <summary>Every mesh of scenery, with all its places.</summary>
	public readonly Dictionary<uint, List<StaticScenery.Place>> Scenery = new();
	public readonly HashSet<uint> Ground = new();
	/// <summary>Tags that say what is solid (class 8080A66C).</summary>
	public readonly HashSet<uint> Solids = new();
	public readonly List<MapLamps.Lamp> Lamps = new();
	public readonly List<MapTable.Row> Things = new();

	const uint SceneryHolder = 0x808082D5, GroundClass = 0x80808567, SolidClass = 0x8080A66C, LampClass = 0x8080854B;

	public static MapLayout Read( MarathonMount mount, uint map )
	{
		var layout = new MapLayout();
		var areas = new HashSet<uint>();
		// Data blocks name their contents a few words in.
		uint Find( MapTable.Row row, uint wanted )
		{
			for ( int at = row.At; at + 4 <= Math.Min( row.Table.Length, row.At + 0x40 ); at += 4 )
				if ( mount.TagClass( TigerArray.U32( row.Table, at ) ) == wanted ) return TigerArray.U32( row.Table, at );
			return 0;
		}

		foreach ( uint container in MapTable.Containers( mount.ReadTag( map ), mount.Hash64 ) )
		{
			if ( mount.ReadTag( container ) is not { } tables ) continue;
			foreach ( uint table in MapTable.Tables( tables ) )
			{
				if ( mount.ReadTag( table ) is not { } rows ) continue;
				foreach ( var row in MapTable.Rows( rows ) )
				{
					switch ( row.Data )
					{
						case MapTable.Scenery:
							if ( Find( row, SceneryHolder ) is > 0 and var holder && areas.Add( holder ) && mount.ReadTag( TigerArray.U32( mount.ReadTag( holder ), 8 ) ) is { } area )
								foreach ( var (mesh, places) in StaticScenery.Read( area ).Meshes )
								{
									if ( !layout.Scenery.TryGetValue( mesh, out var all ) ) layout.Scenery[mesh] = all = new();
									all.AddRange( places );
								}
							break;
						case MapTable.Terrain:
							if ( Find( row, GroundClass ) is > 0 and var tile ) layout.Ground.Add( tile );
							break;
						case MapTable.Collision:
							if ( Find( row, SolidClass ) is > 0 and var solid ) layout.Solids.Add( solid );
							break;
						case MapTable.Lights:
							if ( Find( row, LampClass ) is > 0 and var lamps ) layout.Lamps.AddRange( MapLamps.Read( mount.ReadTag( lamps ), mount.ReadTag, mount.ReadTagData ) );
							break;
						default:
							layout.Things.Add( row );
							break;
					}
				}
			}
		}
		return layout;
	}
}

/// <summary>
/// A map's collision. The ground is there all the time. Everything else, some 37 million triangles on a large map,
/// is made in squares around whoever needs it, and let go once they have left.
/// </summary>
internal sealed class MapSolids
{
	const float Metre = MapModels.Metre, Cell = 12, Near = 110, Far = 160;
	const int Workers = 8;

	/// <summary>A shape where it stands; its axes include its scale.</summary>
	readonly record struct Place( uint Shape, Vector3 X, Vector3 Y, Vector3 Z, Vector3 Origin );

	MarathonMount _mount;
	readonly List<Place> _ground = new();
	readonly Dictionary<(int X, int Y), List<Place>> _squares = new();
	readonly Dictionary<(int X, int Y), GameObject> _made = new();
	readonly ConcurrentDictionary<uint, HavokShape.Mesh> _shapes = new();
	readonly HashSet<(int X, int Y)> _making = new();
	/// <summary>Whether the ground has been asked for, and whether the squares around the first places are made.</summary>
	bool _started, _ready;
	/// <summary>Squares where players start, which have to be there before they are.</summary>
	readonly HashSet<(int X, int Y)> _kept = new();
	const int Most = 4000;
	const double Budget = 4;
	float _lastFrame;
	double _spent;

	/// <summary>Squares the navigation mesh doesn't know yet, and ones it has had. What it knows stays when a square goes.</summary>
	readonly HashSet<(int X, int Y)> _new = new(), _known = new();

	internal int Made => _made.Count;
	internal int Unwalked => _new.Count;

	/// <summary>Everything solid, with room above and below.</summary>
	public BBox? Bounds
	{
		get
		{
			var all = _squares.Values.SelectMany( x => x ).Select( x => x.Origin * Metre ).ToArray();
			return all.Length == 0 ? null : BBox.FromPoints( all ).Grow( 30 * Metre );
		}
	}

	/// <summary>Squares that have become solid within reach of any of these places, nearest first, each of them once.</summary>
	public List<BBox> TakeNew( IReadOnlyList<Vector3> places, float reach, int most )
	{
		BBox Box( (int X, int Y) k ) => new( new Vector3( k.X, k.Y ) * Cell * Metre, new Vector3( k.X + 1, k.Y + 1 ) * Cell * Metre );
		var some = _new.Select( k => (Key: k, Away: places.Count == 0 ? float.MaxValue : places.Min( p => p.WithZ( 0 ).Distance( Box( k ).Center ) )) )
			.Where( k => k.Away < reach ).OrderBy( k => k.Away ).Take( most ).ToArray();
		foreach ( var (key, _) in some )
		{
			_new.Remove( key );
			_known.Add( key );
		}
		return some.Select( k => Box( k.Key ) ).ToList();
	}

	public static MapSolids Read( MarathonMount mount, MapLayout layout )
	{
		var solids = new MapSolids { _mount = mount };
		foreach ( uint tag in layout.Solids )
		{
			var d = mount.ReadTag( tag );
			var (count, list) = TigerArray.Of( d, 0x48 );
			foreach ( var p in HavokShape.Places( mount.ReadTag( TigerArray.U32( d, 0x58 ) ) ) )
			{
				if ( p.Shape >= count || TigerArray.U32( d, list + p.Shape * 4 ) is 0 or 0xFFFFFFFF ) continue;
				var place = new Place( TigerArray.U32( d, list + p.Shape * 4 ), p.X * p.Scale.x, p.Y * p.Scale.y, p.Z * p.Scale.z, p.Origin );
				// Ground is made in map coordinates, so it has no place of its own.
				if ( p.Origin.IsNearZeroLength ) { solids._ground.Add( place ); continue; }
				var key = Square( p.Origin );
				if ( !solids._squares.TryGetValue( key, out var square ) ) solids._squares[key] = square = new();
				square.Add( place );
			}
			var (grounds, stands) = TigerArray.Of( d, 0x18 );
			for ( int i = 0; i < grounds; i++ )
				if ( mount.ReadTag( TigerArray.U32( d, stands + i * 4 ) ) is { } holder )
					solids._ground.Add( new( TigerArray.U32( holder, 0x10 ), new( 1, 0, 0 ), new( 0, 1, 0 ), new( 0, 0, 1 ), Vector3.Zero ) );
		}
		return solids;
	}

	static (int X, int Y) Square( Vector3 metres ) => ((int)MathF.Floor( metres.x / Cell ), (int)MathF.Floor( metres.y / Cell ));

	/// <summary>Makes the squares near any of these places, nearest first, and removes those far from all of them.</summary>
	public async Task Around( Component map, IReadOnlyList<Vector3> places, CancellationToken token, float near = Near )
	{
		if ( !_started )
		{
			_started = true;
			int each = Math.Max( 1, (_ground.Count + Workers - 1) / Workers );
			await GameTask.WhenAll( _ground.Chunk( each ).Select( ( x, i ) => Make( map, $"ground {i}", x, token, null ) ) );
		}
		float Away( (int X, int Y) key )
		{
			var middle = new Vector2( key.X + 0.5f, key.Y + 0.5f ) * Cell;
			return places.Count == 0 ? float.MaxValue : places.Min( p => Vector2.Distance( new Vector2( p.x, p.y ) / Metre, middle ) );
		}
		foreach ( var (key, made) in _made.ToArray() )
			if ( !_kept.Contains( key ) && Away( key ) > Far )
			{
				made?.Destroy();
				_made.Remove( key );
				_new.Remove( key );
			}

		int reach = (int)MathF.Ceiling( near / Cell );
		var wanted = places.Select( p => Square( p / Metre ) ).Distinct().SelectMany( k => Enumerable.Range( -reach, reach * 2 + 1 ).SelectMany( x => Enumerable.Range( -reach, reach * 2 + 1 ).Select( y => (X: k.X + x, Y: k.Y + y) ) ) )
			.Distinct().Where( k => _squares.ContainsKey( k ) && !_made.ContainsKey( k ) && !_making.Contains( k ) ).Select( k => (Key: k, Away: Away( k )) ).Where( k => k.Away < near ).OrderBy( k => k.Away ).Select( k => k.Key ).ToArray();
		if ( !_ready ) _kept.UnionWith( wanted );
		// A few at a time, so that a moving player's new surroundings are asked for again before all the old ones are done.
		foreach ( var group in wanted.Take( !_ready ? int.MaxValue : Workers * 6 ).Chunk( Workers ) )
		{
			if ( token.IsCancellationRequested || !map.IsValid() ) return;
			foreach ( var k in group ) _making.Add( k );
			try { await GameTask.WhenAll( group.Select( k => Make( map, $"solid {k.X} {k.Y}", _squares[k], token, k ) ) ); }
			finally { foreach ( var k in group ) _making.Remove( k ); }
		}
		_ready = true;
	}

	async Task Make( Component map, string name, IReadOnlyList<Place> places, CancellationToken token, (int, int)? key )
	{
		var builders = await GameTask.RunInThreadAsync( () =>
		{
			var points = new List<Vector3>();
			var indices = new List<int>();
			foreach ( var place in places )
			{
				if ( !_shapes.TryGetValue( place.Shape, out var mesh ) )
				{
					try { mesh = HavokShape.Read( _mount.ReadTag( place.Shape ) ); }
					catch ( Exception e ) { Log.Warning( $"Marathon: collision {place.Shape:x8}: {e.Message}" ); }
					_shapes[place.Shape] = mesh;
				}
				if ( mesh is null || mesh.Indices.Count == 0 ) continue;
				int first = points.Count;
				foreach ( var p in mesh.Points ) points.Add( (place.Origin + place.X * p.x + place.Y * p.y + place.Z * p.z) * Metre );
				foreach ( int k in mesh.Indices ) indices.Add( first + k );
			}
			var chunks = new List<ModelBuilder>();
			for ( int start = 0; start < indices.Count; start += Most * 3 )
			{
				var some = indices.GetRange( start, Math.Min( Most * 3, indices.Count - start ) );
				var numbers = new Dictionary<int, int>();
				var used = new List<Vector3>();
				for ( int i = 0; i < some.Count; i++ )
				{
					if ( !numbers.TryGetValue( some[i], out int number ) )
					{
						numbers[some[i]] = number = used.Count;
						used.Add( points[some[i]] );
					}
					some[i] = number;
				}
				chunks.Add( Model.Builder.WithName( $"marathon {name}" ).AddCollisionMesh( used, some ) );
			}
			return chunks;
		} );
		await GameTask.MainThread();
		if ( token.IsCancellationRequested || !map.IsValid() ) return;
		GameObject cell = null;
		foreach ( var builder in builders )
		{
			// The physics engine takes a few milliseconds over each, so only so many go in one frame.
			while ( key is not null && _ready && _lastFrame == Time.Now && _spent > Budget && !token.IsCancellationRequested ) await GameTask.Yield();
			if ( token.IsCancellationRequested || !map.IsValid() )
			{
				cell?.Destroy();
				return;
			}
			if ( _lastFrame != Time.Now ) (_lastFrame, _spent) = (Time.Now, 0);
			var clock = System.Diagnostics.Stopwatch.StartNew();
			if ( cell is null )
			{
				cell = new GameObject( map.GameObject, true, name ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked };
				cell.Tags.Add( "world", "solid" );
			}
			var collider = cell.AddComponent<ModelCollider>( false );
			collider.Static = true;
			collider.Model = builder.Create();
			collider.Enabled = true;
			_spent += clock.Elapsed.TotalMilliseconds;
		}
		if ( key is not { } k ) return;
		if ( _made.TryGetValue( k, out var old ) ) old?.Destroy();
		_made[k] = cell;
		if ( cell is not null && !_known.Contains( k ) ) _new.Add( k );
	}
}
