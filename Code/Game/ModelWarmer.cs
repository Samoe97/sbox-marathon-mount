namespace Marathon.Game;

/// <summary>
/// Has the renderer read new models before they are needed. It reads a model made in code when an object that is drawn first
/// uses it, all such models within one frame, and hundreds at once stop the game for a tenth of a second. So each is first
/// shown for some frames by a speck before the camera, a few at a time. The specks are always there and always move, and only their
/// models change: an object that comes, goes or lies still has the engine make its lists anew, which costs up to 20 ms.
/// </summary>
internal sealed class ModelWarmer
{
	/// <summary>Frames for which each is shown.</summary>
	const int Shown = 4;
	/// <summary>Models that are begun with in a frame, usually and while there is a hurry.</summary>
	const int Few = 2, Many = 12;
	/// <summary>How far before the camera they are, and how small: less than a hundredth of a pixel.</summary>
	const float Away = 60, Size = 0.0002f;

	readonly Queue<(Model[] Models, Action Then)> _waiting = new();
	readonly Queue<(int Due, SceneObject[] Specks, Action Then)> _shown = new();
	readonly List<SceneObject> _specks = new();
	readonly Stack<SceneObject> _idle = new();
	int _frame;

	/// <summary>How many wait or are being shown.</summary>
	public int Count => _waiting.Count + _shown.Count;

	/// <param name="then">Done once the models can be used without a delay.</param>
	/// <param name="models">Those that are null are left out.</param>
	public void Add( Action then, params Model[] models ) => _waiting.Enqueue( ([.. models.Where( m => m is not null )], then) );

	/// <summary>To be called in every frame.</summary>
	/// <param name="hurry">Whether many are to be shown at once.</param>
	public void Update( SceneWorld world, CameraComponent camera, bool hurry )
	{
		_frame++;
		var place = new Transform( camera.WorldPosition + camera.WorldRotation.Forward * (Away + _frame % 2), global::Rotation.Identity, Size );
		while ( _specks.Count < Shown * Many )
		{
			var speck = new SceneObject( world, Model.Cube, place );
			speck.Flags.CastShadows = false;
			_specks.Add( speck );
			_idle.Push( speck );
		}
		foreach ( var speck in _specks ) speck.Transform = place;

		while ( _shown.TryPeek( out var first ) && first.Due <= _frame )
		{
			_shown.Dequeue();
			foreach ( var speck in first.Specks )
			{
				// It would keep the other in memory.
				speck.Model = Model.Cube;
				_idle.Push( speck );
			}
			first.Then();
		}
		for ( int left = hurry ? Many : Few; left > 0 && _waiting.TryPeek( out var next ) && next.Models.Length <= _idle.Count; left -= Math.Max( next.Models.Length, 1 ) )
		{
			_waiting.Dequeue();
			var specks = new SceneObject[next.Models.Length];
			for ( int i = 0; i < specks.Length; i++ ) (specks[i] = _idle.Pop()).Model = next.Models[i];
			_shown.Enqueue( (_frame + Shown, specks, next.Then) );
		}
	}

	/// <summary>Lets go of everything; what was waiting is dropped.</summary>
	public void Clear()
	{
		_waiting.Clear();
		_shown.Clear();
		_idle.Clear();
		foreach ( var speck in _specks ) speck.Delete();
		_specks.Clear();
	}
}
