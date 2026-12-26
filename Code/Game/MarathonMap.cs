using System.Collections.Concurrent;
using System.Threading;
using Marathon.Formats;
using Marathon.Tiger;

namespace Marathon.Game;

/// <summary>
/// One of Marathon's maps, read from the player's own packages while the scene runs: every client builds its own.
/// What can be walked on is made before the scene starts; what can be seen follows, nearest first.
/// </summary>
[Title( "Marathon Map" ), Category( "Marathon" ), Icon( "map" )]
public sealed class MarathonMap : Component
{
	const float Metre = MapModels.Metre;
	/// <summary>Fewer, as the player is already walking around.</summary>
	const int Refiners = 4;
	/// <summary>How many make what comes into sight later.</summary>
	const int Followers = 3;
	/// <summary>Finished pieces that may wait for the main thread before the workers do too.</summary>
	const int Ahead = 400;

	/// <summary>Which map, as named in the map picker.</summary>
	[Property] public string Map { get; set; }

	/// <summary>One mesh with all its places, or a block of several that stand together. Its model is only there while the camera is near enough to see one of them.</summary>
	sealed class Piece
	{
		/// <summary>The meshes, and where in the model each of them stands.</summary>
		public (uint Tag, Transform[] Places)[] Members;
		public Transform[] Transforms;
		/// <summary>Around a block, whose distance counts from here; for any other piece it does from its places.</summary>
		public BBox? Box;
		/// <summary>For each place: 0 if too far to be seen, 1 if drawn with <see cref="Model"/>, 2 if with <see cref="Fine"/>.</summary>
		public byte[] Seen;
		/// <summary>How far from its places it can be seen; 0 for everywhere.</summary>
		public float Reach;
		/// <summary>How far from its places its finest level of detail is seen; 0 if it has none besides what is in <see cref="Model"/>.</summary>
		public float Detail;
		/// <summary>How near the camera has to be for it to cast shadows; 0 for never.</summary>
		public float Shadow;
		/// <summary>A ball around all its places.</summary>
		public Vector3 Middle;
		public float Wide;
		public Model Model;
		/// <summary>The same with its finest level, drawn instead where the camera is near.</summary>
		public Model Fine;
		/// <summary>Its see-through parts, markings and glass, and the same of its finest level.</summary>
		public Model Over, FineOver;
		/// <summary>All copies that are seen, those with and those without the finest level. An object that is in the world never changes: another takes its place.</summary>
		public SceneObject Object, FineObject;
		/// <summary>The see-through parts at each place, objects of their own: of many copies drawn as one, the engine leaves out what is see-through.</summary>
		public (Model Model, SceneObject Object)[] Clear;
		/// <summary>The radius of its largest copy.</summary>
		public float Radius;
		/// <summary>Whether it can't be part of a block: what is see-through is sorted by object.</summary>
		public bool Alone;
		/// <summary>The rows of the map's surfaces it is made of, with how many metres of it a picture covers.</summary>
		public (int Row, float Metres)[] Rows = [];
		public volatile bool Wanted, WantedFine, Making, Empty;

		public uint Tag => Members[0].Tag;
		/// <summary>How far one of its copies is from somewhere.</summary>
		public float Away( int copy, Vector3 from ) => Box is { } box ? box.ClosestPoint( from ).Distance( from ) : Transforms[copy].Position.Distance( from );
	}
	Piece[] _pieces = [];
	/// <summary>A tile of ground: a coarse one that is always there, and a fine one while the camera is near.</summary>
	sealed class Tile
	{
		public uint Tag;
		public BBox Box;
		public SceneObject Object, Fine;
		public Model FineModel;
		public bool WantedFine, Making;
	}
	readonly List<Tile> _ground = new();
	readonly ConcurrentQueue<Tile> _wishedTiles = new();
	/// <summary>The level of detail of ground that isn't near.</summary>
	const int FarGround = 2;
	MapModels.BlendMaps _blends;
	MapSolids _solids;
	readonly ConcurrentQueue<Action> _ready = new();
	/// <summary>Better materials. Any change to one makes the engine set up everything it draws anew, so they are changed together with everything else.</summary>
	readonly ConcurrentQueue<Action> _refined = new();
	/// <summary>Finished models that aren't in use yet: they are from the next <see cref="Switch"/> on.</summary>
	readonly List<Action> _arrivals = new();
	readonly ModelWarmer _warmer = new();
	/// <summary>What the scenery is made of.</summary>
	MapSurfaces _surfaces;

	/// <summary>Puts new models to use with the next <see cref="Switch"/> after the renderer has read them. While the map loads nobody sees it stop.</summary>
	void Arrive( Action use, params Model[] models )
	{
		if ( _loaded ) _warmer.Add( () => _arrivals.Add( use ), models );
		else _arrivals.Add( use );
	}

	CancellationTokenSource _stop;

	int _tiles = 1;
	/// <summary>Pieces in sight that are still to be made, for tests.</summary>
	internal int Waiting => _tiles + _plants.Count( p => p.Making ) + _pieces.Count( p => p.Wanted && p.Model is null && !p.Empty );
	internal int Pieces => _ground.Count + _pieces.Count( p => p.Model is not null );
	internal int Shown => _pieces.Count( p => p.Model is not null && p.Seen.Any( x => x != 0 ) );
	/// <summary>Pieces that have their finest level now, for tests.</summary>
	internal int Detailed => _pieces.Count( p => p.Fine is not null );
	internal string Report = "";
	MapQuality _quality = MapQuality.Current;

	protected override async Task OnLoad()
	{
		if ( MapKind.Of( Map ) is not { } kind || MarathonMount.Current is not { } mount ) return;
		LampStrength = kind.Look.Lamps;
		_quality = MapQuality.Current;
		_stop = new();
		MapModels.Hurry = true;
		mount.KeepBlocks( BlockCache.Busy );
		(MapModels.Coarse, MapModels.Far) = (_quality.Coarse, _quality.Far);
		MapModels.Look = kind.Look;
		MapModels.Surfaces = _surfaces = new();
		var token = _stop.Token;
		LoadingScreen.Title = $"Loading {kind.Title}";

		var clock = System.Diagnostics.Stopwatch.StartNew();
		var layout = await GameTask.RunInThreadAsync( () => MapLayout.Read( mount, kind.Tag ) );
		if ( token.IsCancellationRequested || !this.IsValid() ) return;
		Report = $"read in {clock.ElapsedMilliseconds} ms; ";
		if ( layout.Sun is { } sun )
			foreach ( var light in Scene.GetAllComponents<DirectionalLight>() ) light.WorldRotation = Rotation.LookAt( -sun );

		LoadingScreen.Title = $"Loading {kind.Title}: ground";
		_solids = await GameTask.RunInThreadAsync( () => MapSolids.Read( mount, layout, kind.Solid * _quality.Solid ) );
		if ( token.IsCancellationRequested || !this.IsValid() ) return;
		await _solids.Around( this, Scene.GetAllComponents<SpawnPoint>().Select( x => x.WorldPosition ).ToArray(), token, 18 );
		Report += $"ground by {clock.ElapsedMilliseconds} ms; ";
		_ = Walk( _solids, token );
		_lamps = layout.Lamps.Where( l => l.Reach > 0.3f ).Select( l => new Light { Lamp = l } ).ToArray();
		_heights = kind.Look is { Rift: > 0 } or { Mist: > 0 } ? GameTask.RunInThreadAsync( () => GroundHeights.Read( mount, layout.Ground ) ) : Task.FromResult<GroundHeights>( null );
		_ = LightRooms( mount, layout.Rooms, kind.Look, token );
		LoadingScreen.Title = $"Loading {kind.Title}: scenery";
		_ = Draw( mount, layout, kind.Sight * _quality.Sight, _quality.Sizes, token );
		// The engine cleans up its memory when the loading screen goes, and making all this leaves a lot to clean up.
		while ( !_loaded && !token.IsCancellationRequested && this.IsValid() && clock.Elapsed.TotalSeconds < LongestLoad )
		{
			Take( 12 );
			await GameTask.DelayRealtime( 1 );
		}
	}

	protected override void OnStart()
	{
		if ( Application.IsDedicatedServer || MarathonMount.Current is not { } mount || MapKind.Of( Map )?.Look.Sky?.Make( mount ) is not { } sky ) return;
		foreach ( var box in Scene.GetAllComponents<SkyBox2D>() ) box.SkyMaterial = sky;
	}

	/// <summary>Seconds after which the player is let in, whatever is still missing.</summary>
	const float LongestLoad = 40;

	/// <summary>Creates what the workers have finished, for so many milliseconds.</summary>
	void Take( double most )
	{
		var clock = System.Diagnostics.Stopwatch.StartNew();
		while ( clock.Elapsed.TotalMilliseconds < most && _ready.TryDequeue( out var add ) ) add();
	}

	/// <summary>Makes the models in sight on worker threads, and then those that come into sight. The main thread puts them in the world, a few each frame.</summary>
	async Task Draw( MarathonMount mount, MapLayout layout, float share, float sizes, CancellationToken token )
	{
		var clock = System.Diagnostics.Stopwatch.StartNew();
		var spawn = Scene.GetAllComponents<SpawnPoint>().FirstOrDefault()?.WorldPosition ?? Vector3.Zero;
		var blends = await GameTask.RunInThreadAsync( () => MapModels.BlendMaps.Read( mount, layout.Ground ) );
		await GameTask.MainThread();
		if ( token.IsCancellationRequested ) return;
		blends.Create();
		MapModels.Heights = await _heights;
		await GameTask.MainThread();
		var (pieces, plants) = await GameTask.RunInThreadAsync( () => (Survey( mount, layout, share, sizes, _quality.Large ), Sow( mount, layout, _quality )) );
		await GameTask.MainThread();
		if ( token.IsCancellationRequested ) return;
		_pieces = pieces;
		Glaze( layout );
		_ = Fill( mount, layout, token );
		_plants = plants;
		_blends = blends;
		_tiles = layout.Ground.Count;
		_from = spawn;
		foreach ( bool _ in Wish() ) { }
		var tiles = new ConcurrentQueue<uint>( layout.Ground );
		async Task Tiles()
		{
			await GameTask.WorkerThread();
			while ( !token.IsCancellationRequested && tiles.TryDequeue( out uint tile ) )
			{
				try { await Ground( mount, tile, blends ); }
				catch ( Exception e ) { Log.Warning( $"Marathon: ground {tile:x8}: {e}" ); }
				Interlocked.Decrement( ref _tiles );
			}
			await Work( mount, token, false );
		}
		await GameTask.WhenAll( Enumerable.Range( 0, _quality.Workers ).Select( _ => Tiles() ) );
		Report += $"all {_pieces.Count( p => p.Wanted )} pieces in sight of {_pieces.Length} after {clock.ElapsedMilliseconds} ms; ";
		_loaded = true;
		MapModels.Hurry = false;
		mount.KeepBlocks( BlockCache.Idle );
		mount.Images.Trim();
		for ( int i = 0; i < Followers; i++ ) _ = Work( mount, token, true );
		int rough = mount.RoughMaterials.Count;
		async Task Refine() { while ( !token.IsCancellationRequested && await MapModels.Refine( mount, _refined.Enqueue ) ) { } }
		await GameTask.WhenAll( Enumerable.Range( 0, Refiners ).Select( _ => Refine() ) );
		Report += $"{rough} materials refined by {clock.ElapsedMilliseconds} ms; ";
		while ( !token.IsCancellationRequested )
		{
			await Refine();
			mount.Images.Trim();
			await GameTask.DelayRealtime( 500 );
		}
	}


	/// <summary>Every mesh of the map and from where it can be seen, without its geometry.</summary>
	/// <param name="share">See <see cref="MapKind.Sight"/>.</param>
	/// <param name="sizes">See <see cref="MapQuality.Sizes"/>.</param>
	/// <param name="large">See <see cref="MapQuality.Large"/>.</param>
	static Piece[] Survey( MarathonMount mount, MapLayout layout, float share, float sizes, float large )
	{
		var scenery = layout.Scenery.ToArray();
		var pieces = new Piece[scenery.Length];
		mount.InParallel( (scenery.Length + 63) / 64, run =>
		{
			for ( int i = run * 64; i < Math.Min( scenery.Length, run * 64 + 64 ); i++ )
			{
				try
				{
					if ( MapModels.Sight( mount, scenery[i].Key ) is not { } sight ) continue;
					var places = scenery[i].Value.Select( p => new Transform( p.Position * Metre, p.Rotation.Normal, p.Scale ) ).ToArray();
					float radius = sight.Radius * places.Max( p => p.Scale.x );
					var box = BBox.FromPoints( places.Select( p => p.Position ) );
					pieces[i] = new()
					{
						Members = [(scenery[i].Key, [global::Transform.Zero])],
						Alone = sight.Glass,
						Transforms = places,
						Seen = new byte[places.Length],
						Middle = box.Center,
						Wide = box.Size.Length / 2,
						Radius = radius * Metre,
						Reach = (MathF.Min( sight.Reach == 0 ? float.MaxValue : sight.Reach * (radius > large ? 1 : share), radius * sizes ) + radius) * Metre,
					};
				}
				catch ( Exception e ) { Log.Warning( $"Marathon: map piece {scenery[i].Key:x8}: {e.Message}" ); }
			}
		} );
		return Join( pieces.Where( p => p is not null ) );
	}

	/// <summary>Pieces with no more copies than this go into blocks, unless they are larger than <see cref="Largest"/>.</summary>
	const int Few = 16;
	const float Largest = 32 * Metre;
	/// <summary>Up to which distances things are seen together, and how long the sides of their blocks are, in metres.</summary>
	static readonly (float Reach, float Side)[] _sorts = [(35, 24), (70, 32), (140, 64), (float.MaxValue, 64)];

	/// <summary>
	/// Puts pieces that stand near each other, have few copies and are seen from about as far into blocks. The renderer goes over a list with an
	/// entry for every mesh whenever an object comes or goes, so fewer of them make that shorter.
	/// </summary>
	static Piece[] Join( IEnumerable<Piece> pieces )
	{
		var joined = new List<Piece>();
		var blocks = new Dictionary<(int Sort, int X, int Y, int Z), List<(Piece Piece, Transform Place)>>();
		foreach ( var piece in pieces )
		{
			if ( piece.Alone || piece.Transforms.Length > Few || piece.Radius > Largest )
			{
				joined.Add( piece );
				continue;
			}
			int sort = piece.Reach <= 0 ? _sorts.Length - 1 : Array.FindIndex( _sorts, s => piece.Reach - piece.Radius <= s.Reach * Metre );
			float side = _sorts[sort].Side * Metre;
			foreach ( var place in piece.Transforms )
			{
				var key = (sort, (int)MathF.Floor( place.Position.x / side ), (int)MathF.Floor( place.Position.y / side ), (int)MathF.Floor( place.Position.z / side ));
				if ( !blocks.TryGetValue( key, out var block ) ) blocks[key] = block = new();
				block.Add( (piece, place) );
			}
		}
		foreach ( var block in blocks.Values )
		{
			var box = BBox.FromPoints( block.Select( x => x.Place.Position ) );
			joined.Add( new()
			{
				Members = block.GroupBy( x => x.Piece.Tag ).Select( g => (g.Key, g.Select( x => x.Place.WithPosition( x.Place.Position - box.Center ) ).ToArray()) ).ToArray(),
				Transforms = [new Transform( box.Center )],
				Box = box,
				Seen = new byte[1],
				Middle = box.Center,
				Wide = box.Size.Length / 2,
				Radius = block.Max( x => x.Piece.Radius ),
				Reach = block.Any( x => x.Piece.Reach == 0 ) ? 0 : block.Max( x => x.Piece.Reach ),
			} );
		}
		return joined.ToArray();
	}

	/// <summary>
	/// Water and glass are objects of their own: of many copies drawn as one, the engine leaves out what is see-through.
	/// </summary>
	readonly List<SceneObject> _water = new();

	/// <summary>Every surface of water, a couple of hundred at most. The large ones are part of the view, so they are always there.</summary>
	async Task Fill( MarathonMount mount, MapLayout layout, CancellationToken token )
	{
		foreach ( var (tag, rows) in layout.Water )
		{
			ModelBuilder builder = null;
			try { builder = await MapModels.Water( mount, tag ); }
			catch ( Exception e ) { Log.Warning( $"Marathon: water {tag:x8}: {e}" ); }
			await GameTask.MainThread();
			if ( token.IsCancellationRequested || !this.IsValid() ) return;
			if ( builder is null ) continue;
			var model = MarathonMount.Holding( builder.Create() );
			foreach ( var row in rows )
			{
				var made = Prepare( new SceneObject( Scene.SceneWorld, model, new Transform( row.Position * Metre, row.Rotation.Normal, row.Scale ) ), false );
				made.RenderingEnabled = true;
				_water.Add( made );
			}
		}
	}

	/// <summary>Every pane of glass, by number.</summary>
	MapPane[] _panes = [];
	readonly Dictionary<(uint, int), Task<Model>> _glass = new();

	/// <summary>Puts up the panes.</summary>
	void Glaze( MapLayout layout )
	{
		var panes = new List<MapPane>();
		foreach ( var (kind, rows) in layout.Glass )
		{
			foreach ( var row in rows )
			{
				var go = new GameObject( GameObject, true, "glass" ) { NetworkMode = NetworkMode.Never };
				go.Flags |= GameObjectFlags.NotSaved;
				go.Tags.Add( "world", "solid", "glass" );
				go.WorldTransform = new Transform( row.Position * Metre, row.Rotation.Normal, row.Scale );
				var pane = go.AddComponent<MapPane>();
				(pane.Owner, pane.Number, pane.Kind) = (this, panes.Count, kind);
				panes.Add( pane );
				if ( !kind.Solid ) continue;
				var box = go.AddComponent<BoxCollider>();
				(box.Center, box.Scale, box.Static, box.Surface) = (kind.Box.Center, kind.Box.Size, true, Surface.FindByName( "glass" ));
			}
		}
		_panes = panes.ToArray();
		if ( layout.Glass.Any( x => x.Kind.Cracked >= 0 ) ) Audio.MarathonAudio.Preload( MapPane.Sounds );
	}

	/// <summary>Panes with pieces still falling.</summary>
	internal readonly List<MapPane> Breaking = new();

	internal MapPane Pane( int number ) => number >= 0 && number < _panes.Length && _panes[number].IsValid() ? _panes[number] : null;

	/// <summary>A model of glass, made the first time it is needed.</summary>
	internal Task<Model> Glass( uint model, uint owner, int group )
	{
		if ( _glass.TryGetValue( (model, group), out var known ) ) return known;
		return _glass[(model, group)] = Make();
		async Task<Model> Make()
		{
			ModelBuilder builder = null;
			await GameTask.WorkerThread();
			try { builder = await MapModels.Pane( MarathonMount.Current, model, owner, group ); }
			catch ( Exception e ) { Log.Warning( $"Marathon: glass {model:x8}: {e}" ); }
			return await MapModels.OnMain( () => builder is null ? null : MarathonMount.Holding( builder.Create() ) );
		}
	}

	async Task Ground( MarathonMount mount, uint tag, MapModels.BlendMaps blends )
	{
		if ( await MapModels.Ground( mount, tag, blends, FarGround ) is not { } builder ) return;
		_ready.Enqueue( () =>
		{
			var model = MarathonMount.Holding( builder.Create() );
			_ground.Add( new() { Tag = tag, Box = model.Bounds, Object = Prepare( new SceneObject( Scene.SceneWorld, model, global::Transform.Zero ), true, true ) } );
		} );
	}

	/// <summary>Makes a tile's fine version.</summary>
	async Task Ground( MarathonMount mount, Tile tile )
	{
		ModelBuilder builder = null;
		try { builder = await MapModels.Ground( mount, tile.Tag, _blends, 0 ); }
		catch ( Exception e ) { Log.Warning( $"Marathon: ground {tile.Tag:x8}: {e}" ); }
		_ready.Enqueue( () =>
		{
			var model = builder is null ? null : MarathonMount.Holding( builder.Create() );
			Arrive( () =>
			{
				tile.Making = false;
				if ( tile.WantedFine ) tile.FineModel = model;
			}, model );
		} );
	}

	/// <summary>Switches tiles of ground between coarse and fine, and asks for what is missing.</summary>
	void WishGround( Vector3 eye )
	{
		foreach ( var tile in _ground )
		{
			float away = tile.Box.ClosestPoint( eye ).Distance( eye ), near = _quality.Ground * Metre;
			tile.WantedFine = away < (tile.FineModel is null ? near : near + Step);
			if ( !tile.WantedFine ) tile.FineModel = null;
			else if ( tile.FineModel is null && !tile.Making && !_rushing )
			{
				tile.Making = true;
				_wishedTiles.Enqueue( tile );
			}
			if ( tile.FineModel is null == tile.Fine is null ) continue;
			_changes.Add( () =>
			{
				tile.Object.RenderingEnabled = tile.FineModel is null;
				Retire( tile.Fine );
				tile.Fine = tile.FineModel is null ? null : Prepare( new SceneObject( Scene.SceneWorld, tile.FineModel, global::Transform.Zero ), true, true );
			} );
		}
	}

	/// <summary>What the camera needs and isn't there yet, nearest first. Replaced whenever the camera has moved.</summary>
	ConcurrentQueue<(Piece Piece, bool Fine)> _wished = new();

	/// <summary>Makes what is wished for.</summary>
	/// <param name="stays">Waits for more when there is nothing left to do.</param>
	async Task Work( MarathonMount mount, CancellationToken token, bool stays )
	{
		await GameTask.WorkerThread();
		while ( !token.IsCancellationRequested )
		{
			if ( _ready.Count > Ahead )
			{
				await Task.Delay( 20 );
				continue;
			}
			if ( _wishedTiles.TryDequeue( out var tile ) )
			{
				await Ground( mount, tile );
				continue;
			}
			if ( _wishedPlants.TryDequeue( out var plant ) )
			{
				await Grow( mount, plant );
				continue;
			}
			if ( !_wished.TryDequeue( out var wish ) )
			{
				if ( !stays ) return;
				await Task.Delay( 100 );
				continue;
			}
			var (piece, fine) = wish;
			lock ( piece )
			{
				if ( piece.Making || piece.Empty || !(fine ? piece.WantedFine : piece.Wanted) || (fine ? piece.Fine : piece.Model) is not null ) continue;
				piece.Making = true;
			}
			(ModelBuilder Builder, ModelBuilder Clear, float Detail, (int Row, float Metres)[] Rows)? made = null;
			try { made = await MapModels.Scenery( mount, piece.Members, fine ); }
			catch ( Exception e ) { Log.Warning( $"Marathon: map piece {piece.Tag:x8}: {e}" ); }
			_ready.Enqueue( () =>
			{
				if ( made is not { } some )
				{
					piece.Making = false;
					if ( fine ) piece.Detail = 0;
					else piece.Empty = true;
					return;
				}
				if ( !(fine ? piece.WantedFine : piece.Wanted) )
				{
					piece.Making = false;
					return;
				}
				var model = MarathonMount.Holding( some.Builder.Create() );
				var clear = some.Clear is null ? null : some.Clear == some.Builder ? model : MarathonMount.Holding( some.Clear.Create() );
				Arrive( () =>
				{
					piece.Making = false;
					if ( !(fine ? piece.WantedFine : piece.Wanted) ) return;
					float radius = piece.Box is null ? model.Bounds.Size.Length / 2 * piece.Transforms.Max( t => t.Scale.x ) : piece.Radius;
					piece.Rows = [.. piece.Rows.Concat( some.Rows ).GroupBy( x => x.Row ).Select( g => (g.Key, g.Max( x => x.Metres )) )];
					if ( fine ) (piece.Fine, piece.FineOver) = (model, clear);
					else
					{
						piece.Over = clear;
						piece.Shadow = radius > Shadowed ? (ShadowReach + radius * ShadowSizes) * _quality.Shadows : 0;
						piece.Model = model;
						piece.Detail = some.Detail == 0 ? 0 : some.Detail * Metre + (piece.Box is null ? radius : 0);
					}
				}, model, clear == model ? null : clear );
			} );
		}
	}

	/// <summary>Pieces with a smaller radius than this cast no shadow. The mount's own limit, for speed.</summary>
	const float Shadowed = 0.8f * Metre;
	/// <summary>Shadows are cast up to this far and this many times the piece's radius. The mount's own limit: the renderer keeps buffers for every copy that casts one, which took 1.6 GB of video memory on Cryo Archive.</summary>
	const float ShadowReach = 40 * Metre, ShadowSizes = 15;

	static SceneObject Prepare( SceneObject made, bool shadow, bool on = false )
	{
		// Off before anything else: see Show.
		made.RenderingEnabled = false;
		made.Tags.Add( "world" );
		made.Flags.CastShadows = shadow;
		// Others the engine takes into its lists only once they have been still for 60 frames, and then makes all lists anew a second time.
		made.Flags.IsStatic = true;
		if ( on ) made.RenderingEnabled = true;
		return made;
	}

	/// <summary>How far the camera goes before things are switched again.</summary>
	internal const float Step = 25 * Metre;
	/// <summary>Copies are shown this much farther than they have to be, and stay for twice as far: each object that is replaced makes a switch take longer.</summary>
	const float Behind = Step;
	/// <summary>Least seconds between switching: usually, and while the map loads or the camera has just been put somewhere else, which also counts as arriving for so many seconds.</summary>
	const float Soon = 6, SoonArriving = 0.8f, Arriving = 5;
	/// <summary>
	/// A switch is felt while moving. So it waits until the camera has been still for so many seconds or has gone on by
	/// <see cref="Step"/> or, if something is due, for this many seconds.
	/// </summary>
	const float Still = 0.7f, Longest = 10;
	RealTimeSince _moved, _switched;
	bool _loaded;
	RealTimeUntil _next;
	RealTimeSince _jumped;
	/// <summary>Faster than this, in units a second, no finest levels are made: they would be behind the camera before they are there. A runner goes some 8 m/s.</summary>
	const float Rushing = 12 * Metre;
	bool _rushing, _slowed;
	/// <summary>Where the camera was when its speed was last taken.</summary>
	Vector3 _pacedAt;
	RealTimeSince _paced;
	/// <summary>Where the camera was a frame ago.</summary>
	Vector3 _last;
	/// <summary>Where things are being looked at from, and how much farther they are seen on this screen. Levels of detail go by size on screen.</summary>
	Vector3 _from;
	float _wide = 1;
	/// <summary>How many points of the screen something is wide that is as wide as it is far away.</summary>
	float _points = 1000;
	/// <summary>Nothing is looked at from nearer than this.</summary>
	const float Closest = Metre;
	/// <summary>The switch that is being prepared: it takes several frames, with this many milliseconds of each.</summary>
	IEnumerator<bool> _switching;
	const float Slice = 1.5f;

	/// <summary>
	/// Keeps the copies within reach of the camera in the world and no others. The graphics card hides each copy at its own distance.
	/// Making, switching, changing or deleting any object of the world costs the engine some 10 ms in the frame it happens in, the same for one as
	/// for thousands. So all that is to change is worked out first, a little in each frame, and then done in one.
	/// </summary>
	void Show( CameraComponent camera )
	{
		var eye = camera.WorldPosition;
		bool jumped = eye.Distance( _last ) > Step;
		if ( eye.Distance( _last ) > Time.Delta * Metre ) _moved = 0;
		_last = eye;
		if ( jumped ) _jumped = 0;
		if ( jumped || _paced > 0.5f )
		{
			bool was = _rushing;
			_rushing = !jumped && eye.Distance( _pacedAt ) / _paced > Rushing;
			// What was left out on the way is due.
			_slowed |= was && !_rushing;
			_pacedAt = eye;
			_paced = 0;
		}

		bool arriving = !_loaded || _jumped < Arriving;
		float gone = eye.Distance( _from );
		bool due = _slowed || _arrivals.Count > 0 || !_refined.IsEmpty || gone > Step;
		if ( jumped || _switching is null && _next && due && (arriving || _moved > Still || gone > Step || _switched > Longest) )
		{
			// What was half prepared for elsewhere.
			TurnAll();
			_from = eye;
			_wide = Math.Clamp( Screen.Width / 1920 / MathF.Tan( MathX.DegreeToRadian( Math.Clamp( camera.FieldOfView, 60, 120 ) / 2 ) ), 1, _quality.Wide );
			_points = Screen.Width / 2 / MathF.Tan( MathX.DegreeToRadian( Math.Clamp( camera.FieldOfView, 5, 150 ) / 2 ) );
			_slowed = false;
			_next = arriving ? SoonArriving : Soon;
			foreach ( var use in _arrivals ) use();
			_arrivals.Clear();
			_switching = Switch().GetEnumerator();
		}
		if ( _switching is null || Go( _switching, jumped ) ) return;
		_switching = null;
		_switched = 0;
		TurnAll();
		if ( _loaded ) Better();
	}

	/// <returns>Whether there is more to do.</returns>
	static bool Go( IEnumerator<bool> work, bool all )
	{
		var clock = System.Diagnostics.Stopwatch.StartNew();
		while ( work.MoveNext() ) if ( !all && clock.Elapsed.TotalMilliseconds > Slice ) return true;
		return false;
	}

	/// <summary>Works out all that is to change; stops now and then.</summary>
	IEnumerable<bool> Switch()
	{
		WishGround( _from );
		foreach ( bool stop in Wish() ) yield return stop;
		_surfaces.Turn();
		foreach ( bool stop in WishPlants( _from, _wide ) ) yield return stop;
		_changes.Add( () =>
		{
			foreach ( var pane in _panes ) if ( pane.IsValid() ) pane.See( _from, _quality.Margin * Metre );
			WishRooms( _from );
		} );
	}

	/// <summary>Looks at every piece, and asks for those that are missing, nearest first.</summary>
	IEnumerable<bool> Wish()
	{
		var wished = new List<(float Away, Piece Piece, bool Fine)>();
		int done = 0;
		foreach ( var piece in _pieces )
		{
			if ( ++done % 32 == 0 ) yield return true;
			if ( Look( piece ) is { } more ) wished.Add( (more.Away, piece, more.Fine) );
		}
		_wished = new( wished.OrderBy( x => x.Away ).Select( x => (x.Piece, x.Fine) ) );
	}

	/// <summary>Works out which copies of a piece are to be seen, and whether its models can go.</summary>
	/// <returns>What is still to be made, if anything: the piece itself or its finest level.</returns>
	(float Away, bool Fine)? Look( Piece piece )
	{
		float reach = piece.Reach == 0 ? float.MaxValue : piece.Reach * _wide + _quality.Margin * Metre;
		if ( piece.Model is null && piece.Middle.Distance( _from ) - piece.Wide > reach )
		{
			piece.Wanted = false;
			return null;
		}
		float detail = piece.Detail == 0 ? 0 : piece.Detail * _wide * _quality.Detail + _quality.Margin * Metre;
		// How a copy this far away is to be seen, with some leeway.
		byte Due( float away, float more ) => away >= reach + more ? (byte)0 : piece.Fine is not null && away < detail + more ? (byte)2 : (byte)1;

		float nearest = float.MaxValue;
		// Whether copies are missing, and how many are only still there.
		bool missing = false;
		int shown = 0, stale = 0;
		for ( int i = 0; i < piece.Transforms.Length; i++ )
		{
			float away = piece.Away( i, _from );
			nearest = MathF.Min( nearest, away );
			if ( piece.Model is null ) continue;
			missing |= Due( away, 0 ) > piece.Seen[i];
			if ( piece.Seen[i] > 0 ) shown++;
			if ( piece.Seen[i] > Due( away, 2 * Behind ) ) stale++;
		}
		if ( piece.Model is not null && nearest < reach + 2 * Behind )
		{
			// The camera goes on for a while before this is looked at again.
			float closest = MathF.Max( nearest - (piece.Box is null ? piece.Radius : 0) - Step, Closest );
			float points = _points * Metre / closest * (piece.Box is null ? piece.Transforms.Max( t => t.Scale.x ) : 1);
			foreach ( var (row, metres) in piece.Rows ) _surfaces.Want( row, points * metres );
		}
		bool dark = piece.Object is { } old && old.Flags.CastShadows;
		bool shadow = piece.Shadow > 0 && nearest < piece.Shadow + (dark ? Behind : Step);
		if ( missing || stale * 4 > shown ) Sort( piece, away => Due( away, Behind ), shadow );
		else if ( piece.Object is not null && (dark ? !shadow : nearest < piece.Shadow) ) Place( piece, 1, piece.Seen.Count( x => x == 1 ), shadow );
		if ( piece.Over is not null || piece.FineOver is not null || piece.Clear is not null )
		{
			for ( int i = 0; i < piece.Transforms.Length; i++ )
			{
				var clear = piece.Away( i, _from ) > ClearReach + piece.Radius * ClearSizes ? null : piece.Seen[i] switch { 1 => piece.Over, 2 => piece.FineOver, _ => null };
				if ( clear != piece.Clear?[i].Model ) _views.Add( (piece, i, clear) );
			}
		}
		piece.Wanted = piece.Reach == 0 || nearest < reach + (piece.Model is null ? 0 : _quality.Kept * Metre);
		piece.WantedFine = piece.Wanted && detail > 0 && nearest < detail + (piece.Fine is null ? 0 : 2 * Behind);
		if ( !piece.WantedFine && piece.Fine is not null )
		{
			_changes.Add( () =>
			{
				Hold( piece.Fine, piece.FineOver );
				(piece.Fine, piece.FineOver) = (null, null);
			} );
		}
		if ( !piece.Wanted )
		{
			if ( piece.Model is not null ) _changes.Add( () => Drop( piece ) );
			return null;
		}
		if ( piece.Making || piece.Empty ) return null;
		if ( piece.Model is null ) return (nearest, false);
		return piece.WantedFine && piece.Fine is null && !_rushing ? (nearest, true) : null;
	}

	/// <summary>Markings and glass are seen up to this far and this many times the piece's radius. The mount's own limit.</summary>
	const float ClearReach = 45 * Metre, ClearSizes = 25;

	/// <summary>Copies whose see-through parts are to change.</summary>
	readonly List<(Piece Piece, int Copy, Model Clear)> _views = new();
	/// <summary>Whatever else is to change.</summary>
	readonly List<Action> _changes = new();

	/// <summary>Works out anew how each copy of a piece is seen.</summary>
	void Sort( Piece piece, Func<float, byte> due, bool shadow )
	{
		// How many copies there are of each kind, and whether they are others than before.
		var (coarse, fine) = ((Count: 0, Changed: false), (Count: 0, Changed: false));
		for ( int i = 0; i < piece.Transforms.Length; i++ )
		{
			byte was = piece.Seen[i], seen = piece.Seen[i] = due( piece.Away( i, _from ) );
			if ( seen == 1 ) coarse.Count++;
			if ( seen == 2 ) fine.Count++;
			if ( seen == was ) continue;
			coarse.Changed |= seen == 1 || was == 1;
			fine.Changed |= seen == 2 || was == 2;
		}
		if ( coarse.Changed ) Place( piece, 1, coarse.Count, shadow );
		if ( fine.Changed ) Place( piece, 2, fine.Count, piece.Shadow > 0 );
	}

	/// <summary>Has all copies of a piece that are seen this way shown as one object, in place of the one that showed them.</summary>
	void Place( Piece piece, byte seen, int count, bool shadow )
	{
		var some = new Transform[count];
		for ( int i = 0, n = 0; i < piece.Seen.Length && n < count; i++ ) if ( piece.Seen[i] == seen ) some[n++] = piece.Transforms[i];
		var (model, old) = seen == 2 ? (piece.Fine, piece.FineObject) : (piece.Model, piece.Object);
		_filled.Add( (model, some, shadow, old, made => { if ( seen == 2 ) piece.FineObject = made; else piece.Object = made; }) );
	}

	/// <summary>Shows other see-through parts of one copy, or none.</summary>
	void View( Piece piece, int copy, Model clear )
	{
		piece.Clear ??= new (Model, SceneObject)[piece.Transforms.Length];
		piece.Clear[copy].Object?.Delete();
		piece.Clear[copy] = (clear, clear is null ? null : Prepare( new SceneObject( Scene.SceneWorld, clear, piece.Transforms[copy] ), false, true ));
	}

	/// <summary>Takes all of a piece out of the world.</summary>
	static void Drop( Piece piece )
	{
		if ( piece.Model is null ) return;
		piece.Object?.Delete();
		piece.FineObject?.Delete();
		foreach ( var (_, made) in piece.Clear ?? [] ) made?.Delete();
		Hold( piece.Model, piece.Over, piece.Fine, piece.FineOver );
		(piece.Model, piece.Over, piece.Fine, piece.FineOver, piece.Object, piece.FineObject, piece.Clear) = (null, null, null, null, null, null, null);
		Array.Clear( piece.Seen );
	}

	/// <summary>Models and materials of what was taken out of the world, and when they can go.</summary>
	static readonly Queue<(RealTimeUntil Due, object Held)> _retired = new();

	/// <summary>
	/// Keeps models that are no longer used for some seconds: the graphics card may still be drawing the
	/// last frames, and lost its way when a whole map was let go of at once.
	/// </summary>
	static void Hold( params Model[] models ) => _retired.Enqueue( (5, models) );

	/// <summary>Takes an object out of the world, for good.</summary>
	static void Retire( SceneObject made )
	{
		if ( made is null ) return;
		Hold( made.Model );
		made.Delete();
	}

	/// <summary>
	/// Objects of many copies to be made, and what each takes the place of. Whenever an object comes into the world, on or off, or
	/// changes there, the engine makes its lists of still objects anew, which takes it as long for one as for a thousand: hence all in one frame.
	/// </summary>
	readonly List<(Model Model, Transform[] Places, bool Shadow, SceneObject Old, Action<SceneModelInstances> Into)> _filled = new();

	/// <summary>Does all that is due, in one frame.</summary>
	void TurnAll()
	{
		foreach ( var (model, places, shadow, old, into) in _filled )
		{
			Retire( old );
			SceneModelInstances made = null;
			if ( places.Length > 0 )
			{
				made = new( Scene.SceneWorld, model );
				Prepare( made, shadow );
				made.SetInstances( places );
				made.RenderingEnabled = true;
			}
			into( made );
		}
		_filled.Clear();
		foreach ( var (piece, copy, clear) in _views ) View( piece, copy, clear );
		foreach ( var change in _changes ) change();
		_views.Clear();
		_changes.Clear();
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

	/// <summary>The engine's size of a tile of the navigation mesh.</summary>
	const float NavTile = 1024;

	/// <summary>
	/// Keeps a navigation mesh around the enemies, and none without any. The engine would build the whole map's on every core at
	/// once and keep what each worked in, some 50 MB; that took nearly a gigabyte. So it gets its bounds while nothing counts as
	/// solid, and then one tile at a time.
	/// </summary>
	async Task Walk( MapSolids solids, CancellationToken token )
	{
		_ = Follow( token );
		if ( Scene.NavMesh is not { IsEnabled: true } nav || solids.Bounds is not { } bounds ) return;
		bool Over() => token.IsCancellationRequested || !this.IsValid();
		while ( nav.IsGenerating && !Over() ) await GameTask.DelayRealtime( 100 );
		if ( Over() ) return;
		nav.CustomBounds = true;
		nav.Bounds = bounds;
		bool bodies = nav.IncludeStaticBodies;
		nav.IncludeStaticBodies = false;
		try { await nav.Generate( Scene.PhysicsWorld ); }
		finally { nav.IncludeStaticBodies = bodies; }

		float walked = _quality.Walked * Metre;
		var built = new HashSet<(int X, int Y)>();
		static int Of( float x ) => (int)MathF.Floor( x / NavTile );
		static Vector3 Middle( (int X, int Y) t ) => new Vector3( t.X + 0.5f, t.Y + 0.5f ) * NavTile;
		while ( !Over() )
		{
			var near = Scene.GetAllComponents<NavMeshAgent>().Select( x => x.WorldPosition.WithZ( 0 ) ).ToArray();
			if ( near.Length == 0 )
			{
				await GameTask.DelayRealtime( 250 );
				continue;
			}
			// A tile made before all that stands in it was solid is made again.
			foreach ( var square in solids.TakeNew( near, walked + NavTile, 64 ) )
				for ( int x = Of( square.Mins.x ); x <= Of( square.Maxs.x ); x++ )
					for ( int y = Of( square.Mins.y ); y <= Of( square.Maxs.y ); y++ )
						built.Remove( (x, y) );
			float Away( (int X, int Y) t ) => near.Min( p => p.Distance( Middle( t ) ) );
			foreach ( var tile in built.Where( t => Away( t ) > walked * 1.6f + NavTile ).Take( 2 ).ToArray() )
			{
				nav.UnloadTile( Middle( tile ) );
				built.Remove( tile );
			}
			int reach = (int)MathF.Ceiling( walked / NavTile );
			var next = MapSolids.Around( near.Select( p => (Of( p.x ), Of( p.y )) ), reach )
				.Where( t => !built.Contains( t ) )
				.Select( t => (Tile: t, Away: Away( t )) ).Where( t => t.Away < walked ).OrderBy( t => t.Away )
				.Select( t => ((int X, int Y)?)t.Tile ).FirstOrDefault();
			if ( next is not { } some )
			{
				await GameTask.DelayRealtime( 250 );
				continue;
			}
			built.Add( some );
			await nav.GenerateTile( Scene.PhysicsWorld, Middle( some ) );
			await GameTask.Yield();
		}
	}

	/// <summary>One kind of plant of a patch, with its places sorted into squares.</summary>
	sealed class Plant
	{
		public uint Model;
		public int Variant;
		public PlantPatch.Plant Kind;
		public float End;
		public Dictionary<(int X, int Y), List<Transform>> Squares = new();
		public Model Made;
		public SceneModelInstances Object;
		/// <summary>The squares <see cref="Object"/> shows.</summary>
		public (int, int)[] Shown = [];
		public volatile bool Wanted, Making, Empty;
	}
	Plant[] _plants = [];
	/// <summary>Side of a square of plants.</summary>
	const float PlantSquare = 16 * Metre;
	readonly ConcurrentQueue<Plant> _wishedPlants = new();

	/// <summary>Every kind of plant of the map, with its places.</summary>
	static Plant[] Sow( MarathonMount mount, MapLayout layout, MapQuality quality )
	{
		var patches = layout.Plants.ToArray();
		var sown = new List<Plant>[patches.Length];
		mount.InParallel( patches.Length, p =>
		{
			sown[p] = new();
			if ( PlantPatch.Read( mount.ReadTag( patches[p] ), mount.ReadTag, mount.ReadTagData ) is not { } patch ) return;
			for ( int v = 0; v < patch.Plants.Count; v++ )
			{
				var kind = patch.Plants[v];
				if ( kind.Count == 0 ) continue;
				var plant = new Plant { Model = patch.Model, Variant = v, Kind = kind, End = kind.End * quality.Plants };
				for ( int i = 0; i < kind.Count; i++ )
				{
					var place = patch.Place( kind.First + i );
					place.Position *= Metre;
					var square = ((int)MathF.Floor( place.Position.x / PlantSquare ), (int)MathF.Floor( place.Position.y / PlantSquare ));
					if ( !plant.Squares.TryGetValue( square, out var there ) ) plant.Squares[square] = there = new();
					there.Add( place );
				}
				sown[p].Add( plant );
			}
		} );
		return sown.Where( x => x is not null ).SelectMany( x => x ).ToArray();
	}

	/// <summary>Puts the plants around the camera in the world, and asks for the models that are missing.</summary>
	IEnumerable<bool> WishPlants( Vector3 eye, float wide )
	{
		foreach ( var plant in _plants )
		{
			yield return true;
			if ( plant.Empty ) continue;
			float reach = plant.End * wide * Metre + _quality.Margin * Metre;
			var near = plant.Squares.Keys.Where( s => Away( s ) < reach ).ToArray();
			plant.Wanted = near.Length > 0;
			if ( !plant.Wanted )
			{
				if ( plant.Object is not null ) _filled.Add( (null, [], false, plant.Object, _ => plant.Object = null) );
				plant.Made = null;
				plant.Shown = [];
				continue;
			}
			if ( plant.Made is null )
			{
				if ( plant.Making ) continue;
				plant.Making = true;
				_wishedPlants.Enqueue( plant );
				continue;
			}
			if ( near.AsSpan().SequenceEqual( plant.Shown ) ) continue;
			plant.Shown = near;
			var places = new Transform[near.Sum( s => plant.Squares[s].Count )];
			int n = 0;
			foreach ( var square in near )
			{
				plant.Squares[square].CopyTo( places, n );
				n += plant.Squares[square].Count;
			}
			_filled.Add( (plant.Made, places, false, plant.Object, made => plant.Object = made) );
		}
		float Away( (int X, int Y) s ) => new Vector2( MathF.Max( 0, MathF.Abs( eye.x - (s.X + 0.5f) * PlantSquare ) - PlantSquare / 2 ), MathF.Max( 0, MathF.Abs( eye.y - (s.Y + 0.5f) * PlantSquare ) - PlantSquare / 2 ) ).Length;
	}

	/// <summary>Makes a plant's model.</summary>
	async Task Grow( MarathonMount mount, Plant plant )
	{
		ModelBuilder builder = null;
		try { builder = await MapModels.Plant( mount, plant.Model, plant.Variant, plant.Kind, _quality.PlantLevel, plant.End ); }
		catch ( Exception e ) { Log.Warning( $"Marathon: plant {plant.Model:x8} {plant.Variant}: {e}" ); }
		_ready.Enqueue( () =>
		{
			var model = builder is null ? null : MarathonMount.Holding( builder.Create() );
			Arrive( () =>
			{
				plant.Making = false;
				plant.Empty = model is null;
				if ( plant.Wanted ) plant.Made = model;
			}, model );
		} );
	}

	readonly List<SceneCubemap> _rooms = new();
	Task<GroundHeights> _heights;
	MapMist _mist;
	Color _mistColor;

	/// <summary>Gives every room the light and the reflections the game made for it, and everything else light from the sky.</summary>
	async Task LightRooms( MarathonMount mount, IReadOnlyList<RoomLight.Room> rooms, MapLook look, CancellationToken token )
	{
		var pictures = new (byte[] Data, bool Remade, float Strength)[rooms.Count];
		var indoors = new ConcurrentBag<RoomLight.Room>();
		var toSun = -(Scene.GetAllComponents<DirectionalLight>().FirstOrDefault()?.WorldRotation.Forward ?? Vector3.Down);
		var open = new RoomLight.Open( look.Shade, look.Bounce, look.Sun * SunNearby, toSun );
		var everywhere = await GameTask.RunInThreadAsync( () =>
		{
			mount.InParallel( rooms.Count, i =>
			{
				if ( mount.ReadTag( rooms[i].Picture ) is not { Length: >= 8 } header || BitConverter.ToInt32( header, 4 ) != RoomFormat || mount.ReadTagData( rooms[i].Picture ) is not { Length: RoomLight.Length } data ) return;
				// The game's exposure adapts to a dark room; the mount's stays.
				float strength = look.Rooms * rooms[i].Strength * MathF.Pow( MathF.Max( RoomLight.Brightness( data ), 0.004f ), RoomRange - 1 );
				bool turned = rooms[i].Rotation.Forward.x < 0.9999f || rooms[i].Rotation.Up.z < 0.9999f, sky = RoomLight.Sky( data ) > LeastSky;
				if ( !sky ) indoors.Add( rooms[i] );
				if ( turned || sky ) data = RoomLight.Remake( data, rooms[i].Rotation, sky ? open with { Above = open.Above * (1 / strength), Below = open.Below * (1 / strength), Sun = open.Sun * (1 / strength) } : null );
				pictures[i] = (data, turned || sky, strength);
			} );
			return RoomLight.Make( open );
		} );
		await GameTask.MainThread();
		if ( token.IsCancellationRequested || !this.IsValid() ) return;
		if ( Cube( everywhere, true ) is { } all )
		{
			var made = new SceneCubemap( Scene.SceneWorld, all, BBox.FromPositionAndSize( 0, 20000 * Metre ) ) { Priority = -1 };
			made.Tags.Add( "world" );
			_rooms.Add( made );
		}
		for ( int i = 0; i < rooms.Count; i++ )
		{
			var (data, remade, strength) = pictures[i];
			if ( data is null || Cube( data, remade ) is not { } texture ) continue;
			var room = rooms[i];
			var size = room.Box.Size;
			var made = new SceneCubemap( Scene.SceneWorld, texture, new BBox( room.Box.Mins * Metre, room.Box.Maxs * Metre ) )
			{
				Transform = new Transform( room.Taken * Metre, room.Rotation ),
				// Where boxes overlap, the smaller one knows better.
				Priority = (int)(1e6f / (1 + size.x * size.y * size.z)),
				Feathering = RoomEdge,
				TintColor = Color.White * strength,
				RenderingEnabled = false,
			};
			made.Tags.Add( "world" );
			_rooms.Add( made );
		}
		WishRooms( Scene.Camera?.WorldPosition ?? Vector3.Zero );
		if ( look.Mist <= 0 ) return;
		var heights = await _heights;
		var mist = await GameTask.RunInThreadAsync( () => MapMist.Settle( heights, indoors.ToArray(), look.Mist ) );
		await GameTask.MainThread();
		if ( !token.IsCancellationRequested && this.IsValid() ) (_mist, _mistColor) = (mist, look.Haze);
	}

	/// <summary>Switches on the rooms nearest the camera.</summary>
	void WishRooms( Vector3 eye )
	{
		var near = _rooms.Where( r => r.Priority >= 0 ).OrderBy( r => r.ProjectionBounds.ClosestPoint( r.Transform.PointToLocal( eye ) ).Distance( r.Transform.PointToLocal( eye ) ) ).ToArray();
		for ( int i = 0; i < near.Length; i++ ) if ( near[i].RenderingEnabled != i < MostRooms ) near[i].RenderingEnabled = i < MostRooms;
	}

	/// <summary>The engine takes 256 at once, and those too many go missing where they are needed as well.</summary>
	const int MostRooms = 160;

	/// <param name="remade">Made by <see cref="RoomLight"/>; else as the game has it.</param>
	static Texture Cube( byte[] data, bool remade )
	{
		int side = remade ? RoomLight.TurnedSide : RoomLight.Side;
		// Without static usage the engine makes no compressed cube with levels.
		return new TextureCubeBuilder().WithStaticUsage().WithSize( side, side ).WithFormat( remade ? ImageFormat.RGBA16161616F : ImageFormat.BC6H )
			.WithMips( remade ? RoomLight.TurnedLevels : RoomLight.Levels ).WithData( data ).Finish();
	}

	/// <summary>A room with less sky than this, as a share of what is above, does without.</summary>
	const float LeastSky = 0.06f;
	/// <summary>How much of the sun's colour the sky around it adds to the light from there.</summary>
	const float SunNearby = 0.06f;
	/// <summary>BC6H, unsigned: a few pictures without light in them are in another format.</summary>
	const int RoomFormat = 95;
	/// <summary>How far, in units, a room's light fades into its neighbour's.</summary>
	const float RoomEdge = 12;
	/// <summary>How much of the difference between bright rooms and dark ones stays, 0 to 1.</summary>
	const float RoomRange = 0.5f;

	/// <summary>A lamp, and its light while it is lit.</summary>
	sealed class Light
	{
		public MapLamps.Lamp Lamp;
		public SceneLight Object;
		public float Away, Share;
	}

	Light[] _lamps = [];
	const float LampRange = 45;
	RealTimeUntil _lampsNext;
	/// <summary>
	/// Lights that were put out, to be used again elsewhere. Taking one out of the world moves another object to its number, and
	/// then the engine goes over everything it draws; moving and colouring them costs nothing.
	/// </summary>
	readonly Stack<SceneLight> _outPoints = new(), _outSpots = new();
	/// <summary>How many lights of each kind there are.</summary>
	int _lit;
	static readonly Vector3 Away = Vector3.Down * 5000 * Metre;

	/// <summary>Lights the lamps nearest the camera. They come up and go out gradually at the edge of its range.</summary>
	void LightLamps( Vector3 eye )
	{
		if ( !_lampsNext ) return;
		_lampsNext = 0.1f;
		eye /= Metre;
		// All at once: later on each new one would be felt.
		for ( ; _lit < Math.Min( _quality.Lamps, _lamps.Length ); _lit++ )
		{
			_outPoints.Push( new ScenePointLight( Scene.SceneWorld, Away, Metre, Color.Black ) );
			_outSpots.Push( new SceneSpotLight( Scene.SceneWorld, Away, Color.Black ) );
		}
		foreach ( var light in _lamps ) light.Away = light.Lamp.Position.Distance( eye ) - light.Lamp.Reach;
		var near = _lamps.Where( x => x.Away < LampRange ).OrderBy( x => x.Away ).Take( _quality.Lamps ).ToHashSet();
		float edge = near.Count == _quality.Lamps ? near.Max( x => x.Away ) : LampRange;
		foreach ( var light in _lamps )
		{
			if ( !near.Contains( light ) )
			{
				if ( light.Object is null ) continue;
				light.Object.LightColor = Color.Black;
				light.Object.Position = Away;
				(light.Lamp.Cone < 0 ? _outPoints : _outSpots).Push( light.Object );
				light.Object = null;
				continue;
			}
			var lamp = light.Lamp;
			if ( light.Object is null )
			{
				var at = lamp.Position * Metre;
				// Those that go out in this very pass may still hold some.
				if ( !(lamp.Cone < 0 ? _outPoints : _outSpots).TryPop( out var again ) ) continue;
				light.Object = again;
				again.Position = at;
				again.Radius = lamp.Reach * Metre;
				if ( light.Object is SceneSpotLight spot )
				{
					spot.ConeInner = 5;
					spot.ConeOuter = Math.Clamp( MathF.Acos( lamp.Cone ).RadianToDegree(), 10, 85 );
					spot.Rotation = Rotation.LookAt( lamp.Rotation * Vector3.Left );
				}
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

	/// <summary>See <see cref="MapLook.Lamps"/>.</summary>
	internal float LampStrength = 0.5f;

	protected override void OnUpdate()
	{
		if ( Application.IsDedicatedServer ) { _ready.Clear(); return; }
		_surfaces?.Update();
		while ( _retired.TryPeek( out var oldest ) && oldest.Due ) _retired.Dequeue();
		var clock = System.Diagnostics.Stopwatch.StartNew();
		Cost = default;
		Take( 6 );
		if ( Scene.Camera is { } eye ) _warmer.Update( Scene.SceneWorld, eye, _jumped < Arriving );
		Breaking.RemoveAll( p => !p.IsValid() || !p.Fall() );

		Cost.Made = clock.Elapsed.TotalMilliseconds;
		if ( Scene.Camera is not { } camera ) return;
		LightLamps( camera.WorldPosition );
		_mist?.Update( Scene.SceneWorld, camera.WorldPosition, _mistColor, _quality.Mist );
		Cost.Lit = clock.Elapsed.TotalMilliseconds;
		Show( camera );
		Cost.Shown = clock.Elapsed.TotalMilliseconds;
	}

	/// <summary>Puts better materials to use, as many as a frame can take.</summary>
	void Better()
	{
		var clock = System.Diagnostics.Stopwatch.StartNew();
		while ( clock.Elapsed.TotalMilliseconds < 6 && _refined.TryDequeue( out var refine ) ) refine();
	}

	/// <summary>Milliseconds since the start of the last update by when pieces were made, lamps lit and pieces switched, for tests.</summary>
	internal (double Made, double Lit, double Shown) Cost;

	protected override void OnDestroy()
	{
		_stop?.Cancel();
		if ( MarathonMount.Current is { } mount )
		{
			mount.KeepBlocks( BlockCache.Idle );
			mount.Images.Trim();
			// Not at once, for the same reason as the models: a material nobody holds is emptied, even one being drawn.
			lock ( mount.MapMaterials )
			{
				_retired.Enqueue( (5, mount.MapMaterials.ToArray()) );
				mount.MapMaterials.Clear();
			}
			_retired.Enqueue( (5, _surfaces) );
			mount.RoughMaterials.Clear();
		}
		_ready.Clear();
		_warmer.Clear();
		_arrivals.Clear();
		_refined.Clear();
		_switching = null;
		_views.Clear();
		_changes.Clear();
		foreach ( var piece in _pieces ) Drop( piece );
		TurnAll();
		_pieces = [];
		foreach ( var pane in _panes ) if ( pane.IsValid() ) pane.GameObject.Destroy();
		_panes = [];
		_glass.Clear();
		foreach ( var water in _water ) Retire( water );
		_water.Clear();
		foreach ( var plant in _plants ) Retire( plant.Object );
		_plants = [];
		foreach ( var tile in _ground )
		{
			Retire( tile.Object );
			Retire( tile.Fine );
		}
		_ground.Clear();
		foreach ( var room in _rooms ) room.Delete();
		_rooms.Clear();
		_mist?.Delete();
		_mist = null;
		foreach ( var light in _lamps ) light.Object?.Delete();
		foreach ( var light in _outPoints.Concat( _outSpots ) ) light.Delete();
		_outPoints.Clear();
		_outSpots.Clear();
		_lit = 0;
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
	public readonly List<RoomLight.Room> Rooms = new();
	/// <summary>Tags of <see cref="PlantPatch"/>es.</summary>
	public readonly HashSet<uint> Plants = new();
	public readonly List<MapTable.Row> Things = new();
	/// <summary>Models of water surfaces and where they are.</summary>
	public readonly Dictionary<uint, List<MapTable.Row>> Water = new();
	/// <summary>Panes of glass, by kind, in the order the tables have them.</summary>
	public readonly List<(PaneKind Kind, List<MapTable.Row> Places)> Glass = new();
	/// <summary>The way to the sun, at the time of day the map is played at.</summary>
	public Vector3? Sun;

	const uint SceneryHolder = 0x808082D5, GroundClass = 0x80808567, SolidClass = 0x8080A66C, LampClass = 0x8080854B, RoomClass = 0x80807F4B, PlantClass = 0x8080857D, DayClass = 0x80808346, PathsClass = 0x80808349, PathClass = 0x8080ACD3;

	/// <summary>
	/// A map's day: the time it is played at (0x18, a share of the day) and a tag that names four paths (0x10). The first is the
	/// sun's: ways to it, evenly spread over the day, from 0x70 on. That it is the sun's is read off the pictures: it fits the light in them.
	/// </summary>
	static Vector3? SunOf( MarathonMount mount, MapTable.Row row )
	{
		if ( row.At + 0x20 > row.Table.Length ) return null;
		uint paths = TigerArray.U32( row.Table, row.At + 0x10 );
		if ( mount.TagClass( paths ) != PathsClass || mount.ReadTag( paths ) is not { Length: >= 0x14 } all ) return null;
		uint first = TigerArray.U32( all, 0x10 );
		if ( mount.TagClass( first ) != PathClass || mount.ReadTag( first ) is not { Length: >= 0x80 } path ) return null;
		int count = (path.Length - 0x70) / 16, at = 0x70 + Math.Clamp( (int)(BitConverter.ToSingle( row.Table, row.At + 0x18 ) * count), 0, count - 1 ) * 16;
		var way = new Vector3( BitConverter.ToSingle( path, at ), BitConverter.ToSingle( path, at + 4 ), BitConverter.ToSingle( path, at + 8 ) );
		return MathF.Abs( way.Length - 1 ) < 0.05f ? way : null;
	}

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
						case MapTable.Spots:
							if ( MapLamps.Spot( mount.ReadTag( TigerArray.U32( row.Table, row.At + 0x10 ) ), row.Position, row.Rotation, mount.ReadTag, mount.ReadTagData ) is { } spot ) layout.Lamps.Add( spot );
							break;
						case MapTable.Rooms:
							if ( Find( row, RoomClass ) is > 0 and var rooms ) layout.Rooms.AddRange( RoomLight.Read( mount.ReadTag( rooms ) ) );
							break;
						case MapTable.Plants:
							if ( Find( row, PlantClass ) is > 0 and var plants ) layout.Plants.Add( plants );
							break;
						case MapTable.Water:
							if ( Find( row, GearModel.ClassHash ) is > 0 and var water )
							{
								if ( !layout.Water.TryGetValue( water, out var same ) ) layout.Water[water] = same = new();
								same.Add( row );
							}
							break;
						case DayClass:
							layout.Sun = SunOf( mount, row );
							layout.Things.Add( row );
							break;
						default:
							layout.Things.Add( row );
							break;
					}
				}
			}
		}
		foreach ( var alike in layout.Things.GroupBy( t => t.Entity ) )
			if ( PaneKind.Of( mount, alike.Key ) is { } pane ) layout.Glass.Add( (pane, alike.ToList()) );
		return layout;
	}
}

/// <summary>
/// A map's collision. The ground is there all the time. Everything else, some 37 million triangles on a large map,
/// is made in squares around whoever needs it, and let go once they have left.
/// </summary>
internal sealed class MapSolids
{
	const float Metre = MapModels.Metre, Cell = 12;
	/// <summary>See <see cref="MapKind.Solid"/>. Squares go when half as far again.</summary>
	readonly float _near;
	float Far => _near * 1.45f;
	MapSolids( float near ) => _near = near;
	const int Workers = 8;

	/// <summary>A shape where it stands; its axes include its scale. A wide one is in every square it covers, each with its part of it.</summary>
	readonly record struct Place( uint Shape, Vector3 X, Vector3 Y, Vector3 Z, Vector3 Origin, bool Wide = false )
	{
		public Vector3 At( Vector3 p ) => Origin + X * p.x + Y * p.y + Z * p.z;
	}

	MarathonMount _mount;
	readonly List<Place> _ground = new();
	readonly Dictionary<(int X, int Y), List<Place>> _squares = new();
	readonly Dictionary<(int X, int Y), GameObject> _made = new();
	/// <summary>Shapes read lately. All of them together would be some 37 million triangles, so they go when there are too many.</summary>
	readonly ConcurrentDictionary<uint, HavokShape.Mesh> _shapes = new();
	int _shapeIndices;
	const int MostShapeIndices = 2_000_000;
	readonly HashSet<(int X, int Y)> _making = new();
	/// <summary>Whether the ground has been asked for, and whether the squares around the first places are made.</summary>
	bool _started, _ready;
	/// <summary>Squares where players start, which have to be there before they are.</summary>
	readonly HashSet<(int X, int Y)> _kept = new();
	const int Most = 4000;
	const double Budget = 1.5;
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

	/// <summary>Squares of a grid and those up to this many away from them, each once.</summary>
	public static IEnumerable<(int X, int Y)> Around( IEnumerable<(int X, int Y)> squares, int reach )
	{
		var steps = Enumerable.Range( -reach, reach * 2 + 1 );
		return squares.Distinct().SelectMany( k => steps.SelectMany( x => steps.Select( y => (k.X + x, k.Y + y) ) ) ).Distinct();
	}

	/// <summary>Squares that have become solid within reach of any of these places, nearest first, each of them once.</summary>
	public List<BBox> TakeNew( IReadOnlyList<Vector3> places, float reach, int most )
	{
		static BBox Box( (int X, int Y) k ) => new( new Vector3( k.X, k.Y ) * Cell * Metre, new Vector3( k.X + 1, k.Y + 1 ) * Cell * Metre );
		var some = _new.Select( k => (Key: k, Away: places.Count == 0 ? float.MaxValue : places.Min( p => p.WithZ( 0 ).Distance( Box( k ).Center ) )) )
			.Where( k => k.Away < reach ).OrderBy( k => k.Away ).Take( most ).ToArray();
		foreach ( var (key, _) in some )
		{
			_new.Remove( key );
			_known.Add( key );
		}
		return some.Select( k => Box( k.Key ) ).ToList();
	}

	public static MapSolids Read( MarathonMount mount, MapLayout layout, float near )
	{
		var solids = new MapSolids( near ) { _mount = mount };
		var placed = new List<Place>();
		foreach ( uint tag in layout.Solids )
		{
			var d = mount.ReadTag( tag );
			var (count, list) = TigerArray.Of( d, 0x48 );
			foreach ( var p in HavokShape.Places( mount.ReadTag( TigerArray.U32( d, 0x58 ) ) ) )
			{
				if ( p.Shape >= count || TigerArray.U32( d, list + p.Shape * 4 ) is 0 or 0xFFFFFFFF ) continue;
				placed.Add( new( TigerArray.U32( d, list + p.Shape * 4 ), p.X * p.Scale.x, p.Y * p.Scale.y, p.Z * p.Scale.z, p.Origin ) );
			}
			var (grounds, stands) = TigerArray.Of( d, 0x18 );
			for ( int i = 0; i < grounds; i++ )
				if ( mount.ReadTag( TigerArray.U32( d, stands + i * 4 ) ) is { } holder )
					solids._ground.Add( new( TigerArray.U32( holder, 0x10 ), new( 1, 0, 0 ), new( 0, 1, 0 ), new( 0, 0, 1 ), Vector3.Zero ) );
		}

		var shapes = placed.Where( p => !p.Origin.IsNearZeroLength ).Select( p => p.Shape ).Distinct().ToArray();
		var boxes = new BBox?[shapes.Length];
		mount.InParallel( shapes.Length, i => boxes[i] = HavokShape.Box( mount.ReadTag( shapes[i] ) ) );
		var sizes = shapes.Zip( boxes ).ToDictionary( x => x.First, x => x.Second );
		foreach ( var place in placed )
		{
			// Ground is made in map coordinates, so it has no place of its own.
			if ( place.Origin.IsNearZeroLength ) { solids._ground.Add( place ); continue; }
			if ( sizes[place.Shape] is not { } size ) continue;
			// Some floors reach hundreds of metres from their origin: going by that alone, they would be gone under a player's feet.
			var covers = BBox.FromPoints( size.Corners.Select( place.At ) );
			var (from, to, home) = (Square( covers.Mins ), Square( covers.Maxs ), Square( place.Origin ));
			bool wide = from.X < home.X - 1 || from.Y < home.Y - 1 || to.X > home.X + 1 || to.Y > home.Y + 1;
			if ( !wide ) (from, to) = (home, home);
			for ( int x = from.X; x <= to.X; x++ )
				for ( int y = from.Y; y <= to.Y; y++ )
				{
					if ( !solids._squares.TryGetValue( (x, y), out var square ) ) solids._squares[(x, y)] = square = new();
					square.Add( place with { Wide = wide } );
				}
		}
		return solids;
	}

	static (int X, int Y) Square( Vector3 metres ) => ((int)MathF.Floor( metres.x / Cell ), (int)MathF.Floor( metres.y / Cell ));

	/// <summary>Makes the squares near any of these places, nearest first, and removes those far from all of them.</summary>
	public async Task Around( Component map, IReadOnlyList<Vector3> places, CancellationToken token, float near = 0 )
	{
		if ( near == 0 ) near = _near;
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
		foreach ( var (key, made) in _made.Where( x => !_kept.Contains( x.Key ) && Away( x.Key ) > Far ).Take( 4 ).ToArray() )
		{
			made?.Destroy();
			_made.Remove( key );
			_new.Remove( key );
		}

		int reach = (int)MathF.Ceiling( near / Cell );
		var wanted = Around( places.Select( p => Square( p / Metre ) ), reach )
			.Where( k => _squares.ContainsKey( k ) && !_made.ContainsKey( k ) && !_making.Contains( k ) )
			.Select( k => (Key: k, Away: Away( k )) ).Where( k => k.Away < near ).OrderBy( k => k.Away )
			.Select( k => k.Key ).ToArray();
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

	/// <summary>A shape's triangles, or null if it can't be read.</summary>
	HavokShape.Mesh Shape( uint tag )
	{
		if ( _shapes.TryGetValue( tag, out var mesh ) ) return mesh;
		try { mesh = HavokShape.Read( _mount.ReadTag( tag ) ); }
		catch ( Exception e ) { Log.Warning( $"Marathon: collision {tag:x8}: {e.Message}" ); }
		if ( Interlocked.Add( ref _shapeIndices, mesh?.Indices.Count ?? 0 ) > MostShapeIndices )
		{
			_shapes.Clear();
			Interlocked.Exchange( ref _shapeIndices, 0 );
		}
		return _shapes[tag] = mesh;
	}

	/// <summary>All triangles of these shapes in map coordinates; of the wide ones only those that touch the square.</summary>
	(List<Vector3> Points, List<int> Indices) Gather( IReadOnlyList<Place> places, (int X, int Y)? key )
	{
		var points = new List<Vector3>();
		var indices = new List<int>();
		foreach ( var place in places )
		{
			if ( Shape( place.Shape ) is not { Indices.Count: > 0 } mesh ) continue;
			if ( !place.Wide || key is not { } square )
			{
				int first = points.Count;
				foreach ( var p in mesh.Points ) points.Add( place.At( p ) * Metre );
				foreach ( int k in mesh.Indices ) indices.Add( first + k );
				continue;
			}
			var (low, high) = (new Vector2( square.X, square.Y ) * Cell, new Vector2( square.X + 1, square.Y + 1 ) * Cell);
			var numbers = new Dictionary<int, int>();
			for ( int i = 0; i + 2 < mesh.Indices.Count; i += 3 )
			{
				Vector3 a = place.At( mesh.Points[mesh.Indices[i]] ), b = place.At( mesh.Points[mesh.Indices[i + 1]] ), c = place.At( mesh.Points[mesh.Indices[i + 2]] );
				var (least, most) = (Vector3.Min( a, Vector3.Min( b, c ) ), Vector3.Max( a, Vector3.Max( b, c ) ));
				if ( least.x > high.x || least.y > high.y || most.x < low.x || most.y < low.y ) continue;
				for ( int k = i; k < i + 3; k++ )
				{
					if ( !numbers.TryGetValue( mesh.Indices[k], out int number ) )
					{
						numbers[mesh.Indices[k]] = number = points.Count;
						points.Add( place.At( mesh.Points[mesh.Indices[k]] ) * Metre );
					}
					indices.Add( number );
				}
			}
		}
		return (points, indices);
	}

	async Task Make( Component map, string name, IReadOnlyList<Place> places, CancellationToken token, (int, int)? key )
	{
		var builders = await GameTask.RunInThreadAsync( () =>
		{
			var (points, indices) = Gather( places, key );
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
