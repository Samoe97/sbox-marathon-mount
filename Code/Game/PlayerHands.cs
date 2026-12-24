using Marathon.Formats;

namespace Marathon.Game;

/// <summary>
/// Shows the arms of the player's own model on the gun, moved by Marathon's first-person clips. Few player models come
/// with separate arms, so the whole body is drawn a second time with everything but the arms gathered at the
/// shoulders. What is worn comes along. A body without the usual arm bones is left to the runner's arms.
/// </summary>
internal sealed class PlayerHands( TigerSkeleton runner, string[] runnerNames )
{
	const float Scale = 39.37f;
	readonly HandFit.Rest runnerRest = new( runnerNames, runner.ModelPosition.Select( x => x * Scale ).ToArray(), runner.ModelRotation, runner.Parent );

	HandFit fit;
	SkinnedModelRenderer source, copy;
	readonly List<(ModelRenderer Worn, ModelRenderer Copy)> clothes = new();
	GameObject holding;
	int shown;
	RealTimeUntil nextLook;

	/// <summary>Whether the player's own arms are there to be posed; if not, the runner's are shown.</summary>
	public bool Update( GameObject viewModel, GameObject player, SkinnedModelRenderer main )
	{
		if ( HandSettings.Hands == HandSettings.Marathon || !player.IsValid() )
		{
			Clear();
			holding = null;
			return false;
		}
		// A gun just drawn has a view model of its own, without the copy.
		if ( nextLook || viewModel != holding || copy.IsValid() && !source.IsValid() )
		{
			nextLook = 0.5f;
			holding = viewModel;
			Look( viewModel, player, main );
		}
		return copy.IsValid() && fit is not null;
	}

	public void Clear()
	{
		if ( copy.IsValid() ) copy.GameObject.Destroy();
		copy = null;
		source = null;
		fit = null;
		shown = 0;
		clothes.Clear();
	}

	/// <summary>Finds the body the player is seen with, and copies it if it isn't the one that was copied last.</summary>
	void Look( GameObject viewModel, GameObject player, SkinnedModelRenderer main )
	{
		var (body, fitted) = Body( player, main );
		if ( body is null )
		{
			Clear();
			return;
		}
		var worn = Worn( body, fitted ).ToArray();
		int look = HashCode.Combine( body, body.Model, body.BodyGroups, body.MaterialGroup, body.Tint, body.MaterialOverride );
		foreach ( var item in worn ) look = HashCode.Combine( look, item, item.Model, item.BodyGroups, item.MaterialGroup, item.Tint );
		if ( copy.IsValid() && copy.GameObject.Parent == viewModel && look == shown ) return;

		Clear();
		source = body;
		fit = fitted;
		shown = look;
		copy = Copy( viewModel, body );
		foreach ( var item in worn )
		{
			var dressed = Copy( copy.GameObject, item );
			dressed.BoneMergeTarget = copy;
			clothes.Add( (item, dressed) );
		}
	}

	/// <summary>
	/// The body the player is seen with. An add-on may put a model of its own on the player and hide the usual body, so
	/// another whole body on the player comes first.
	/// </summary>
	(SkinnedModelRenderer, HandFit) Body( GameObject player, SkinnedModelRenderer main )
	{
		foreach ( var other in player.Components.GetAll<SkinnedModelRenderer>( FindMode.EnabledInSelfAndDescendants ) )
		{
			if ( other == main || !Usable( other ) || other.BoneMergeTarget.IsValid() || other.Tags.HasAny( "viewmodel", "clothing" ) ) continue;
			if ( other.Components.GetInAncestorsOrSelf<BaseCombatWeapon>().IsValid() ) continue;
			if ( HandFit.For( other.Model, runnerRest ) is { } fitted ) return (other, fitted);
		}
		return Usable( main ) && HandFit.For( main.Model, runnerRest ) is { } own ? (main, own) : (null, null);
	}

	static bool Usable( ModelRenderer r ) => r.IsValid() && r.Model is { IsError: false };

	/// <summary>What is worn on a body and reaches its arms.</summary>
	static IEnumerable<SkinnedModelRenderer> Worn( SkinnedModelRenderer body, HandFit fit ) =>
		body.Components.GetAll<SkinnedModelRenderer>( FindMode.EnabledInSelfAndDescendants )
			.Where( x => x != body && x.BoneMergeTarget == body && Usable( x ) && fit.Reaches( x.Model ) );

	static SkinnedModelRenderer Copy( GameObject parent, SkinnedModelRenderer from )
	{
		var o = new GameObject( parent, true, "player_hands" );
		o.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		var r = o.Components.Create<SkinnedModelRenderer>();
		r.CopyFrom( from );
		r.UseAnimGraph = false;
		r.RenderType = ModelRenderer.ShadowRenderType.Off;
		r.RenderOptions.Game = true;
		r.RenderOptions.Overlay = false;
		return r;
	}

	/// <summary>Poses the arms as the runner's are posed: bones in metres against the camera.</summary>
	public void Pose( Transform[] bones, bool visible )
	{
		copy.RenderOptions.Game = visible;
		foreach ( var (_, item) in clothes )
			if ( item.IsValid() ) item.RenderOptions.Game = visible;
		if ( visible ) fit.Pose( copy, bones, Scale );
	}
}

/// <summary>Whose hands hold the guns.</summary>
public static partial class HandSettings
{
	public const int Marathon = 1;

	[ConVar( "marathon_hands", ConVarFlags.Saved, Help = "Whose hands hold Marathon's guns in first person: 0 those of your player model, 1 always a Marathon runner's." )]
	public static int Hands { get; set; }
}
