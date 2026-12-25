using Marathon.Formats;

namespace Marathon.Game;

/// <summary>
/// A kind of glass pane that a map places: a model of nothing but glass that holds the pane whole, cracked and as the
/// shards left in its frame, each as a group of parts. Some only have the shards, and some can't be broken.
/// </summary>
/// <param name="Owner">The gear part that says what the model is made of.</param>
/// <param name="Whole">The group to start with; <paramref name="Cracked"/> and <paramref name="Shards"/> are -1 if it can't be broken.</param>
/// <param name="Solid">Whether anything stands in the way: not where only shards are left.</param>
/// <param name="Box">Around the pane, in units.</param>
/// <param name="Chunks">Models of the pieces that fly off, with their owners.</param>
internal sealed record PaneKind( uint Model, uint Owner, int Whole, int Cracked, int Shards, bool Solid, BBox Box, (uint Model, uint Owner)[] Chunks )
{
	const uint PartClass = 0x8080BADB;
	const int Glass = 8, Edges = 9, Late = 10;

	/// <summary>The kind of pane an entity is; null for anything else.</summary>
	public static PaneKind Of( MarathonMount mount, ulong entity )
	{
		if ( !mount.Hash64.TryGetValue( entity, out uint tag ) || mount.ReadTag( tag ) is not { } d ) return null;
		if ( ModelOf( mount, d ) is not { } found ) return null;
		var model = GearModel.Read( mount.ReadTag( found.Model ) );
		var parts = model.Meshes.SelectMany( m => m.Parts ).ToArray();
		if ( parts.Length == 0 || parts.Any( p => p.Stage is not (Glass or Edges or Late) ) ) return null;
		int groups = parts.Aggregate( 0, ( all, p ) => all | 1 << p.Group );
		bool breaks = groups == 0b111, shards = !breaks && parts.Any( p => p.Stage == Edges );
		var (low, high) = (model.BoundsMin, model.BoundsMax);
		var box = new BBox( new Vector3( low.X, low.Y, low.Z ) * MapModels.Metre, new Vector3( high.X, high.Y, high.Z ) * MapModels.Metre );
		return new( found.Model, found.Owner, breaks ? 2 : 0, breaks ? 1 : -1, breaks ? 0 : -1, !shards, box, breaks ? Flying( mount, d ) : [] );
	}

	static IEnumerable<uint> Parts( MarathonMount mount, byte[] entity )
	{
		for ( int at = 0; at + 4 <= entity.Length; at += 4 )
			if ( BitConverter.ToUInt32( entity, at ) is var tag && mount.TagClass( tag ) == PartClass ) yield return tag;
	}

	static (uint Model, uint Owner)? ModelOf( MarathonMount mount, byte[] entity )
	{
		foreach ( uint part in Parts( mount, entity ) )
			if ( mount.ModelIn( mount.ReadTag( part ) ) is > 0 and var model ) return (model, part);
		return null;
	}

	/// <summary>One of the pane's parts names the entities that appear when it breaks; those with a model are pieces of it.</summary>
	static (uint, uint)[] Flying( MarathonMount mount, byte[] entity )
	{
		var found = new List<(uint, uint)>();
		foreach ( uint part in Parts( mount, entity ) )
		{
			var d = mount.ReadTag( part );
			for ( int at = 0; at + 8 <= d.Length; at += 8 )
				if ( mount.Hash64.TryGetValue( BitConverter.ToUInt64( d, at ), out uint other ) && mount.TagClass( other ) == EntityClass
					&& ModelOf( mount, mount.ReadTag( other ) ) is { } piece && !found.Contains( piece ) ) found.Add( piece );
		}
		return found.ToArray();
	}

	const uint EntityClass = 0x8080BAAD;
}

/// <summary>A pane of glass on a map: a bullet cracks it, and more shatter it. Every client has its own and tells the others what happened to it.</summary>
[Title( "Marathon Glass" ), Category( "Marathon" )]
public sealed class MapPane : Component, Component.IDamageable
{
	/// <summary>Damage that shatters a pane. The mount's own; the game's isn't known.</summary>
	const float Strength = 60;
	/// <summary>The game's sounds for a crack and for shattering.</summary>
	const uint CrackSound = 0x80B822B5, ShatterSound = 0x80B822F3, FallSound = 0x80B822B8;
	internal static readonly uint[] Sounds = [CrackSound, ShatterSound, FallSound];
	/// <summary>How long pieces fall, in seconds, and how many. The game moves them with its own physics; this is the mount's.</summary>
	const float Falling = 1.6f;
	const int Pieces = 7;

	internal enum Condition { Whole, Cracked, Shattered }

	internal MarathonMap Owner;
	internal int Number;
	internal PaneKind Kind;
	internal Condition State { get; private set; }

	float _hurt;
	SceneObject _shown;
	RealTimeSince _broke;
	readonly List<(SceneObject Object, Vector3 Way, Rotation Spin)> _falling = new();

	void IDamageable.OnDamage( in DamageInfo damage ) => Hurt( damage.Damage, damage.Position );

	internal void Hurt( float damage, Vector3 at )
	{
		if ( Kind is not { Cracked: >= 0 } || State == Condition.Shattered || damage <= 0 ) return;
		_hurt += damage;
		var next = _hurt >= Strength ? Condition.Shattered : Condition.Cracked;
		if ( next != State ) Break( Owner.Map, Number, (int)next, at );
	}

	[Rpc.Broadcast]
	static void Break( string map, int number, int state, Vector3 at )
	{
		foreach ( var here in Sandbox.Game.ActiveScene?.GetAllComponents<MarathonMap>() ?? [] )
			if ( here.Map == map && here.Pane( number ) is { } pane ) pane.Become( (Condition)Math.Clamp( state, 0, 2 ), at );
	}

	/// <summary>Whether what is needed to break it is made already.</summary>
	bool _prepared;
	/// <summary>How near a player has to be for that, in metres. The mount's own.</summary>
	const float Reach = 20;

	/// <summary>Makes what breaking it needs, so that nothing has to be read at that moment.</summary>
	async Task Prepare()
	{
		_prepared = true;
		await Owner.Glass( Kind.Model, Kind.Owner, Kind.Cracked );
		await Owner.Glass( Kind.Model, Kind.Owner, Kind.Shards );
		foreach ( var (chunk, owner) in Kind.Chunks )
			if ( Owner.IsValid() ) await Owner.Glass( chunk, owner, -1 );
	}

	void Become( Condition state, Vector3 at )
	{
		if ( Kind is not { Cracked: >= 0 } || state <= State ) return;
		State = state;
		if ( state == Condition.Shattered && Components.Get<BoxCollider>() is { } solid ) solid.Enabled = false;
		if ( Application.IsDedicatedServer ) return;
		var middle = WorldTransform.PointToWorld( Kind.Box.Center );
		if ( state == Condition.Cracked ) Audio.MarathonAudio.Post( CrackSound, at.IsNearZeroLength ? middle : at );
		else
		{
			Audio.MarathonAudio.Post( ShatterSound, middle );
			Audio.MarathonAudio.Post( FallSound, middle );
		}
		_ = Change( state );
	}

	/// <summary>Panes are gone beyond this many times their size: what is behind them looks the same without. The mount's own limit.</summary>
	const float Far = 50;
	bool _near;

	/// <summary>Shows it while it is near enough to be seen.</summary>
	internal void See( Vector3 eye, float margin )
	{
		float away = WorldPosition.Distance( eye );
		if ( !_prepared && Kind.Cracked >= 0 && away < Reach * MapModels.Metre ) _ = Prepare();
		bool near = away < Kind.Box.Size.Length * WorldScale.x * Far + margin;
		if ( near == _near ) return;
		_near = near;
		if ( _shown is not null ) _shown.RenderingEnabled = near;
		else if ( near ) _ = Change( State );
	}

	/// <summary>Shows it as it is now. The model may have to be made first; until then the old one stays.</summary>
	async Task Change( Condition state )
	{
		var model = await Owner.Glass( Kind.Model, Kind.Owner, state switch { Condition.Whole => Kind.Whole, Condition.Cracked => Kind.Cracked, _ => Kind.Shards } );
		if ( !this.IsValid() || State != state || !Owner.IsValid() ) return;
		_shown?.Delete();
		_shown = model is null ? null : new SceneObject( Scene.SceneWorld, model, WorldTransform ) { Flags = { CastShadows = false }, RenderingEnabled = _near };
		if ( state != Condition.Shattered ) return;
		_broke = 0;
		var random = System.Random.Shared;
		var away = Scene.Camera is { } camera ? (WorldPosition - camera.WorldPosition).WithZ( 0 ).Normal : Vector3.Zero;
		for ( int i = 0; i < Pieces && Kind.Chunks.Length > 0; i++ )
		{
			var (chunk, owner) = Kind.Chunks[i % Kind.Chunks.Length];
			if ( await Owner.Glass( chunk, owner, -1 ) is not { } piece || !this.IsValid() ) return;
			var place = WorldTransform.PointToWorld( Kind.Box.Mins + Kind.Box.Size * new Vector3( 0.5f, random.Float( 0.15f, 0.85f ), random.Float( 0.2f, 0.9f ) ) );
			var way = (away * random.Float( 0.3f, 1.4f ) + Vector3.Random * 0.6f) * MapModels.Metre;
			_falling.Add( (new SceneObject( Scene.SceneWorld, piece, new Transform( place, Rotation.Random ) ) { Flags = { CastShadows = false } }, way, Rotation.Random) );
		}
		Owner.Breaking.Add( this );
	}

	/// <summary>Moves the pieces that are falling; false once they are gone.</summary>
	internal bool Fall()
	{
		float left = 1 - _broke / Falling;
		if ( left <= 0 )
		{
			foreach ( var (piece, _, _) in _falling ) piece.Delete();
			_falling.Clear();
			return false;
		}
		for ( int i = 0; i < _falling.Count; i++ )
		{
			var (piece, way, spin) = _falling[i];
			way += Vector3.Down * 9.81f * MapModels.Metre * Time.Delta;
			piece.Transform = new Transform( piece.Position + way * Time.Delta, piece.Rotation * Rotation.Slerp( Rotation.Identity, spin, Time.Delta * 2 ), MathF.Min( 1, left * 4 ) );
			_falling[i] = (piece, way, spin);
		}
		return true;
	}

	protected override void OnDestroy()
	{
		_shown?.Delete();
		foreach ( var (piece, _, _) in _falling ) piece.Delete();
		_falling.Clear();
	}
}
