using System;
using Marathon.Formats;

namespace Marathon.Game;

/// <summary>
/// Debug view: plays a Marathon animation clip on a Marathon skeleton read from the install, and
/// draws the bones as lines. Tag hashes are hex, e.g. "80AA6FF0" (a part with a skeleton) and
/// "80A7603D" (a clip).
/// </summary>
[Title( "Marathon Animation Preview" ), Category( "Marathon" ), Icon( "accessibility_new" )]
public sealed class TigerAnimPreview : Component
{
	[Property] public string Skeleton { get; set; } = "80AA6FF0";
	[Property] public string Clip { get; set; } = "80A7603D";
	[Property] public float Speed { get; set; } = 1f;
	[Property] public bool Loop { get; set; } = true;

	/// <summary>Current frame, readable by scripts.</summary>
	public float Frame { get; private set; }
	public string Status { get; private set; } = "";

	TigerSkeleton skeleton;
	TigerClip clip;
	string loadedSkeleton, loadedClip;
	Rotation[] localRot, modelRot;
	Vector3[] localPos, modelPos;

	const float MetresToInches = 39.37f;

	public Vector3[] ModelPositions => modelPos;

	void Reload()
	{
		loadedSkeleton = Skeleton;
		loadedClip = Clip;
		skeleton = null;
		clip = null;
		var mount = MarathonMount.Current;
		if ( mount is null ) { Status = "mount not loaded"; return; }

		try
		{
			skeleton = TigerSkeleton.Read( mount.ReadTag( Convert.ToUInt32( Skeleton, 16 ) ) );
			if ( skeleton is null ) { Status = "no skeleton in that tag"; return; }
			int n = skeleton.Count;
			localRot = new Rotation[n]; modelRot = new Rotation[n];
			localPos = new Vector3[n]; modelPos = new Vector3[n];

			if ( !string.IsNullOrWhiteSpace( Clip ) )
				clip = TigerClip.Read( mount.ReadTag( Convert.ToUInt32( Clip, 16 ) ) );

			Status = clip is null
				? $"skeleton {n} bones, rest pose"
				: $"skeleton {n} bones, clip {clip.Bones} bones, {clip.Frames} frames, layout {clip.Layout:X8}";
			Frame = 0;
		}
		catch ( Exception e )
		{
			Status = $"failed: {e.Message}";
			Log.Warning( $"Marathon animation preview: {e}" );
		}
	}

	protected override void OnUpdate()
	{
		if ( Skeleton != loadedSkeleton || Clip != loadedClip ) Reload();
		if ( skeleton is null ) return;

		if ( clip is not null )
		{
			Frame += Time.Delta * TigerClip.FramesPerSecond * Speed;
			float last = Math.Max( clip.Frames - 1, 1 );
			Frame = Loop ? Frame % last : Math.Min( Frame, last );
			clip.Sample( skeleton, Frame, localRot, localPos );
		}
		else
		{
			System.Array.Copy( skeleton.LocalRotation, localRot, skeleton.Count );
			System.Array.Copy( skeleton.LocalPosition, localPos, skeleton.Count );
		}

		skeleton.ToModel( localRot, localPos, modelRot, modelPos );

		var tx = WorldTransform;
		for ( int i = 0; i < skeleton.Count; i++ )
		{
			int p = skeleton.Parent[i];
			var a = tx.PointToWorld( modelPos[i] * MetresToInches );
			if ( p >= 0 )
				DebugOverlay.Line( tx.PointToWorld( modelPos[p] * MetresToInches ), a, Color.Cyan, 0, default, true );
			DebugOverlay.Sphere( new Sphere( a, 0.6f ), Color.Orange, 0, default, true );
		}
	}
}
