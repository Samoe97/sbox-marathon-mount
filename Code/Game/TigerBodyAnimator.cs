using Marathon.Formats;

namespace Marathon.Game;

/// <summary>
/// Plays a Marathon animation clip on a skinned body built by the mount (characters/{model}).
/// The clip is sampled from the game data each frame and written as bone overrides; nothing is
/// authored here. Skeleton is the gear part holding the rig (the part that owns the body).
/// </summary>
[Title( "Marathon Body Animator" ), Category( "Marathon" )]
public sealed class TigerBodyAnimator : Component
{
	const float Scale = 39.37f;

	[Property] public SkinnedModelRenderer Renderer { get; set; }
	[Property] public string Skeleton { get; set; } = "80AA6FF0";
	[Property] public string Clip { get; set; } = "80A7603E";
	[Property] public float Speed { get; set; } = 1f;
	[Property] public bool Loop { get; set; } = true;

	public enum BoneSpace { Local, Model, World }

	/// <summary>Space of the bone overrides. s&amp;box takes model space (relative to the renderer), matching AddBone.</summary>
	[Property] public BoneSpace Space { get; set; } = BoneSpace.Model;

	/// <summary>Raised when a non-looping clip reaches its last frame.</summary>
	public Action Finished { get; set; }

	public float Frame { get; private set; }
	public int FrameCount => clip?.Frames ?? 0;
	public string Status { get; private set; }

	TigerSkeleton skeleton;
	TigerClip clip;
	string loadedSkeleton, loadedClip;
	Rotation[] localRot, modelRot;
	Vector3[] localPos, modelPos;
	string[] boneNames;

	/// <summary>Starts a clip (hex tag hash) from its first frame.</summary>
	public void Play( string clipTag, bool loop, float speed = 1f )
	{
		Clip = clipTag; Loop = loop; Speed = speed; Frame = 0;
		Reload();
	}

	void Reload()
	{
		loadedSkeleton = Skeleton;
		loadedClip = Clip;
		clip = null;
		var mount = MarathonMount.Current;
		if ( mount is null ) { Status = "mount not loaded"; return; }
		try
		{
			if ( skeleton is null || loadedSkeletonHash != Skeleton )
			{
				skeleton = TigerSkeleton.Read( mount.ReadTag( Convert.ToUInt32( Skeleton, 16 ) ) );
				loadedSkeletonHash = Skeleton;
				if ( skeleton is null ) { Status = "no skeleton"; return; }
				localRot = new Rotation[skeleton.Count]; modelRot = new Rotation[skeleton.Count];
				localPos = new Vector3[skeleton.Count]; modelPos = new Vector3[skeleton.Count];
				boneNames = Enumerable.Range( 0, skeleton.Count ).Select( i => BodyModelLoader.BoneName( skeleton, i ) ).ToArray();
			}
			if ( !string.IsNullOrWhiteSpace( Clip ) )
				clip = TigerClip.Read( mount.ReadTag( Convert.ToUInt32( Clip, 16 ) ) );
			Status = clip is null ? "rest pose" : $"{clip.Frames} frames";
		}
		catch ( Exception e ) { Status = e.Message; }
	}

	string loadedSkeletonHash;

	protected override void OnUpdate()
	{
		if ( Skeleton != loadedSkeleton || Clip != loadedClip ) Reload();
		if ( skeleton is null || !Renderer.IsValid() || Renderer.Model is null ) return;

		if ( clip is not null && clip.Frames > 1 )
		{
			Frame += Time.Delta * TigerClip.FramesPerSecond * Speed;
			float last = clip.Frames - 1;
			if ( Frame >= last )
			{
				if ( Loop ) Frame %= last;
				else { Frame = last; var f = Finished; Finished = null; f?.Invoke(); }
			}
			clip.Sample( skeleton, Frame, localRot, localPos );
		}
		else
		{
			Array.Copy( skeleton.LocalRotation, localRot, skeleton.Count );
			Array.Copy( skeleton.LocalPosition, localPos, skeleton.Count );
		}
		skeleton.ToModel( localRot, localPos, modelRot, modelPos );

		var bones = Renderer.Model.Bones;
		for ( int i = 0; i < skeleton.Count; i++ )
		{
			var bone = bones.GetBone( boneNames[i] );
			if ( bone is null ) continue;
			var tx = Space switch
			{
				BoneSpace.Local => new Transform( localPos[i] * Scale, localRot[i] ),
				BoneSpace.Model => new Transform( modelPos[i] * Scale, modelRot[i] ),
				_ => Renderer.WorldTransform.ToWorld( new Transform( modelPos[i] * Scale, modelRot[i] ) ),
			};
			Renderer.SetBoneTransform( bone, tx );
		}
	}

	/// <summary>Model-space transform of a bone in the current pose (inches), or null.</summary>
	public Transform? BoneModelTransform( int index )
	{
		if ( skeleton is null || index < 0 || index >= skeleton.Count ) return null;
		return new Transform( modelPos[index] * Scale, modelRot[index] );
	}
}
