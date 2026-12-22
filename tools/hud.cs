var w = Game.ActiveScene.GetAllComponents<Marathon.MarathonWeapon>().First( x => x.IsActive );
var t = Texture.CreateRenderTarget( "hudtest", ImageFormat.RGBA8888, new Vector2( Screen.Width, Screen.Height ) );
using ( var p = Painter.Begin( t ) ) { p.Clear( new Color( 0.2f, 0.35f, 0.5f ) ); w.DrawCrosshair( p, new Vector2( Screen.Width, Screen.Height ) * 0.5f ); }
await Task.Delay( 100 );
System.IO.File.WriteAllBytes( "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/tools/out/hud.png", t.GetBitmap( 0 ).ToPng() );
return $"{w.WeaponName} {Screen.Width}x{Screen.Height}";
