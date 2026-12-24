namespace Marathon.Game;

/// <summary>
/// Carries the pose of the runner's arms, hands and fingers over to another skeleton. The two may rest in different
/// poses and have their bones' axes turned differently, so each joint is described by what it looks like in the body's
/// resting pose: where it points, and which way the row of knuckles runs. The arms are scaled so that the palms are the
/// same length: the guns are made for the runner's grip.
/// </summary>
internal sealed class HandFit
{
	/// <summary>A skeleton at rest, in inches.</summary>
	internal sealed record Rest( string[] Names, Vector3[] Position, Rotation[] Rotation, int[] Parent );

	enum Kind : byte { Gathered, Driven, Twist, Follow }

	/// <param name="From">The runner's bone that moves this one.</param>
	/// <param name="Turn">From that bone's rotation to this one's.</param>
	/// <param name="Local">Where it rests under its parent.</param>
	/// <param name="Share">How much of the wrist's turn a forearm bone takes on.</param>
	readonly record struct Bone( Kind Kind, int Side, int Parent, int From, Rotation Turn, Transform Local, float Share );

	/// <param name="ForeInUpper">Where the elbow is in the upper arm bone's space.</param>
	/// <param name="Along">From the elbow to the wrist, in the forearm bone's space.</param>
	/// <param name="Palm">The middle of the knuckles in the hand bone's space.</param>
	readonly record struct ArmSide( int Upper, int Fore, int Hand, Vector3 ForeInUpper, Vector3 Along, Transform HandInFore, Vector3 Palm, int RunnerHand, Vector3 RunnerPalm );

	Bone[] bones;
	int[] order;
	readonly ArmSide[] sides = new ArmSide[2];
	float size;
	Model model;
	Transform[] posed;

	static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Model, HandFit[]> known = new();

	/// <summary>The fit for a model, or null if it hasn't got the usual arms.</summary>
	public static HandFit For( Model model, Rest runner )
	{
		if ( !known.TryGetValue( model, out var found ) )
			known.AddOrUpdate( model, found = [Make( model, runner )] );
		return found[0];
	}

	/// <summary>Bones of one arm by what they are, or -1: forearm, hand, three for each finger from the thumb, upper arm.</summary>
	static int[] Joints( string[] names, bool left )
	{
		int Find( params string[] any ) => Array.FindIndex( names, n => any.Any( a => string.Equals( n, a, StringComparison.OrdinalIgnoreCase ) ) );
		string l = left ? "L" : "R";
		string[] fingers = ["thumb", "index", "middle", "ring", "pinky"];
		var joints = new int[18];
		joints[0] = Find( $"arm_lower_{l}", $"ValveBiped.Bip01_{l}_Forearm" );
		joints[1] = Find( $"hand_{l}", $"ValveBiped.Bip01_{l}_Hand" );
		joints[17] = Find( $"arm_upper_{l}", $"ValveBiped.Bip01_{l}_UpperArm" );
		for ( int f = 0; f < 5; f++ )
			for ( int j = 0; j < 3; j++ )
				joints[2 + f * 3 + j] = Find( $"finger_{fingers[f]}_{j}_{l}", $"ValveBiped.Bip01_{l}_Finger{f}{(j == 0 ? "" : $"{j}")}" );
		return joints;
	}

	/// <summary>
	/// Which way each joint of <see cref="Joints"/> points at rest, seen the same way on any skeleton; null without a
	/// whole arm, a hand and the first and last knuckles.
	/// </summary>
	static Rotation?[] Frames( Rest s, int[] joints )
	{
		if ( joints[0] < 0 || joints[1] < 0 || joints[17] < 0 || joints[5] < 0 || joints[11] < 0 ) return null;
		Vector3 At( int joint ) => s.Position[joints[joint]];
		var frames = new Rotation?[18];
		var row = (At( 5 ) - At( 11 )).Normal;
		var palm = (Knuckles( s, joints ) - At( 1 )).Normal;
		var arm = (At( 1 ) - At( 0 )).Normal;
		// An elbow bends forward, about an axis across the arm and the way the body faces.
		frames[0] = Rotation.LookAt( arm, Vector3.Cross( arm, Vector3.Forward ) );
		frames[1] = Rotation.LookAt( palm, row );
		var upper = (At( 0 ) - At( 17 )).Normal;
		frames[17] = Rotation.LookAt( upper, Vector3.Cross( upper, Vector3.Forward ) );
		for ( int f = 0; f < 5; f++ )
		{
			var aside = f == 0 ? Vector3.Cross( palm, row ) : row;
			for ( int j = 0; j < 3; j++ )
			{
				int b = joints[2 + f * 3 + j], next = j < 2 ? joints[3 + f * 3 + j] : -1, last = j > 0 ? joints[1 + f * 3 + j] : -1;
				if ( b < 0 ) break;
				Vector3 along;
				if ( next >= 0 ) along = s.Position[next] - s.Position[b];
				// The fingertip has no joint; its bone lies along the same axis as the one before.
				else if ( last >= 0 ) along = s.Rotation[b] * (s.Rotation[last].Inverse * (s.Position[b] - s.Position[last]));
				else break;
				frames[2 + f * 3 + j] = Rotation.LookAt( along.Normal, aside );
			}
		}
		return frames;
	}

	/// <summary>The middle of the first, second and third finger's knuckles: every hand has these.</summary>
	static Vector3 Knuckles( Rest s, int[] joints ) =>
		(s.Position[joints[5]] + s.Position[joints[11]] + (joints[8] >= 0 ? s.Position[joints[8]] : (s.Position[joints[5]] + s.Position[joints[11]]) / 2)) / 3;

	static HandFit Make( Model model, Rest runner )
	{
		int count = model.BoneCount;
		if ( count == 0 ) return null;
		var rest = new Rest( new string[count], new Vector3[count], new Rotation[count], new int[count] );
		for ( int i = 0; i < count; i++ )
		{
			var at = model.GetBoneTransform( i );
			rest.Names[i] = model.GetBoneName( i );
			rest.Position[i] = at.Position;
			rest.Rotation[i] = at.Rotation;
			rest.Parent[i] = model.GetBoneParent( i );
		}

		var fit = new HandFit { model = model, bones = new Bone[count], posed = new Transform[count], order = Order( rest.Parent ) };
		var driven = new Dictionary<int, (int From, Rotation Turn)>();
		var length = new Vector2();
		for ( int side = 0; side < 2; side++ )
		{
			var own = Joints( rest.Names, side == 0 );
			var his = Joints( runner.Names, side == 0 );
			if ( Frames( rest, own ) is not { } ownFrames || Frames( runner, his ) is not { } hisFrames ) return null;
			for ( int j = 0; j < 18; j++ )
				if ( ownFrames[j] is { } to && hisFrames[j] is { } from )
					driven[own[j]] = (his[j], runner.Rotation[his[j]].Inverse * from * to.Inverse * rest.Rotation[own[j]]);

			Transform ownUpper = new( rest.Position[own[17]], rest.Rotation[own[17]] ), ownFore = new( rest.Position[own[0]], rest.Rotation[own[0]] ), ownHand = new( rest.Position[own[1]], rest.Rotation[own[1]] );
			Transform hisHand = new( runner.Position[his[1]], runner.Rotation[his[1]] );
			var palm = ownHand.PointToLocal( Knuckles( rest, own ) );
			var hisPalm = hisHand.PointToLocal( Knuckles( runner, his ) );
			length += new Vector2( palm.Length, hisPalm.Length );
			var inFore = ownFore.ToLocal( ownHand );
			fit.sides[side] = new ArmSide( own[17], own[0], own[1], ownUpper.PointToLocal( ownFore.Position ), inFore.Position.Normal, inFore, palm, his[1], hisPalm );
		}
		if ( length.x < 0.1f ) return null;
		fit.size = Math.Clamp( length.y / length.x, 0.5f, 2f );

		bool Under( int bone, int parent )
		{
			for ( ; bone >= 0; bone = rest.Parent[bone] )
				if ( bone == parent ) return true;
			return false;
		}
		// A model made from the runner's own skeleton has the same small bones (the palm's, the forearm's).
		var same = new Dictionary<string, int>();
		for ( int i = 0; i < runner.Names.Length; i++ ) same.TryAdd( Hash( runner.Names[i] ), i );

		for ( int i = 0; i < count; i++ )
		{
			int side = Under( i, fit.sides[0].Upper ) ? 0 : Under( i, fit.sides[1].Upper ) ? 1 : -1;
			if ( side < 0 )
			{
				fit.bones[i] = new Bone( Kind.Gathered, rest.Position[i].y >= 0 ? 0 : 1, -1, -1, default, default, 0 );
				continue;
			}
			var arm = fit.sides[side];
			int p = rest.Parent[i];
			var local = p < 0 ? default : new Transform( rest.Position[p], rest.Rotation[p] ).ToLocal( new Transform( rest.Position[i], rest.Rotation[i] ) );
			if ( driven.TryGetValue( i, out var by ) ) fit.bones[i] = new Bone( Kind.Driven, side, p, by.From, by.Turn, local, 0 );
			else if ( Hash( rest.Names[i] ) is { } hash && same.TryGetValue( hash, out int twin ) )
				fit.bones[i] = new Bone( Kind.Driven, side, p, twin, runner.Rotation[twin].Inverse * rest.Rotation[i], local, 0 );
			else if ( p == arm.Fore )
				fit.bones[i] = new Bone( Kind.Twist, side, p, -1, default, local, Math.Clamp( Vector3.Dot( local.Position, arm.Along ) / arm.HandInFore.Position.Length, 0, 1 ) );
			else fit.bones[i] = new Bone( Kind.Follow, side, p, -1, default, local, 0 );
		}
		return fit;
	}

	/// <summary>The hash at the end of an unnamed bone's name (see BodyModelLoader.BoneName), or the name itself.</summary>
	static string Hash( string name ) => name.Length == 12 && name[0] == 'b' && name[3] == '_' ? name[4..] : name;

	/// <summary>Parents before their children.</summary>
	static int[] Order( int[] parent )
	{
		int Depth( int i )
		{
			int depth = 0;
			for ( ; parent[i] >= 0; i = parent[i] ) depth++;
			return depth;
		}
		return Enumerable.Range( 0, parent.Length ).OrderBy( Depth ).ToArray();
	}

	/// <summary>Whether a garment has any of the arms' bones.</summary>
	public bool Reaches( Model garment )
	{
		for ( int i = 0; i < bones.Length; i++ )
			if ( bones[i].Kind != Kind.Gathered && garment.Bones.GetBone( model.GetBoneName( i ) ) is not null ) return true;
		return false;
	}

	/// <summary>How far below the runner's shoulders these are, in inches.</summary>
	const float Lowered = 12f;

	/// <summary>Poses a renderer that sits at the camera.</summary>
	/// <param name="runner">The runner's bones against the camera.</param>
	/// <param name="scale">From their unit to inches.</param>
	public void Pose( SkinnedModelRenderer renderer, Transform[] runner, float scale )
	{
		if ( renderer.Model != model ) return;
		Span<Vector3> shoulder = stackalloc Vector3[2];
		Span<Vector3> elbow = stackalloc Vector3[2];
		Span<Vector3> wrist = stackalloc Vector3[2];
		Span<Rotation> fore = stackalloc Rotation[2];
		Span<Rotation> raised = stackalloc Rotation[2];
		Span<float> twist = stackalloc float[2];
		for ( int side = 0; side < 2; side++ )
		{
			var arm = sides[side];
			var hisHand = runner[arm.RunnerHand];
			var hand = hisHand.Rotation * bones[arm.Hand].Turn;
			wrist[side] = hisHand.Position * scale + hisHand.Rotation * arm.RunnerPalm - hand * (arm.Palm * size);
			fore[side] = runner[bones[arm.Fore].From].Rotation * bones[arm.Fore].Turn;
			elbow[side] = wrist[side] - fore[side] * (arm.HandInFore.Position * size);
			// The runner's upper arms are left out of view, and so may pass close below the eye. These are turned towards a
			// shoulder further down, about the elbow.
			var upper = bones[arm.Upper];
			var rotation = runner[upper.From].Rotation * upper.Turn;
			var toElbow = rotation * arm.ForeInUpper;
			raised[side] = Rotation.FromToRotation( toElbow.Normal, (elbow[side] - runner[upper.From].Position * scale + Vector3.Up * Lowered).Normal ) * rotation;
			shoulder[side] = elbow[side] - raised[side] * (arm.ForeInUpper * size);

			var along = fore[side] * arm.Along;
			var turned = hand * (fore[side] * arm.HandInFore.Rotation).Inverse;
			float angle = 2 * MathF.Atan2( Vector3.Dot( new Vector3( turned.x, turned.y, turned.z ), along ), turned.w );
			if ( angle > MathF.PI ) angle -= 2 * MathF.PI;
			if ( angle < -MathF.PI ) angle += 2 * MathF.PI;
			twist[side] = angle.RadianToDegree();
		}

		foreach ( int i in order )
		{
			var b = bones[i];
			// Everything but the arms goes to the shoulders, out of sight: between two points it has no surface left.
			if ( b.Kind == Kind.Gathered )
			{
				posed[i] = new Transform( shoulder[b.Side], Rotation.Identity, 0.001f );
				continue;
			}
			var arm = sides[b.Side];
			var parent = b.Parent < 0 ? Transform.Zero : posed[b.Parent];
			var rotation = b.Kind switch
			{
				_ when i == arm.Upper => raised[b.Side],
				Kind.Driven => runner[b.From].Rotation * b.Turn,
				Kind.Twist => Rotation.FromAxis( fore[b.Side] * arm.Along, twist[b.Side] * b.Share ) * parent.Rotation * b.Local.Rotation,
				_ => parent.Rotation * b.Local.Rotation,
			};
			var position = i == arm.Hand ? wrist[b.Side] : i == arm.Fore ? elbow[b.Side] : i == arm.Upper ? shoulder[b.Side] : parent.Position + parent.Rotation * (b.Local.Position * size);
			posed[i] = new Transform( position, rotation, size );
		}
		foreach ( var bone in model.Bones.AllBones )
			if ( bone.Index < posed.Length ) renderer.SetBoneTransform( bone, posed[bone.Index] );
	}
}
