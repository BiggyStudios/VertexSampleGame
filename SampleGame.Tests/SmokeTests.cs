using System.Numerics;

using Vertex;
using Vertex.Input;
using Vertex.Rendering;

// The engine keeps its state in statics (the active scene, input, time), so tests mustn't run at the same time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace SampleGame.Tests
{
    /// <summary>
    /// Loads the whole shooter and plays it for a while without a window: the check that a new engine version hasn't
    /// broken the game. Steam stays off, so it runs anywhere.
    /// </summary>
    public class SmokeTests : IDisposable
    {
        public SmokeTests()
        {
            Scene.Active = new Scene();
            Camera.Main = null;
            SimulatedInput.Reset();
            Time.FixedDeltaTime = 1f / 60f;
        }

        public void Dispose()
        {
            Scene.Active.Unload();
            Camera.Main = null;
            SimulatedInput.Reset();
        }

        [Fact]
        public void The_game_loads_and_plays()
        {
            var loop = new GameLoop(new global::SampleGame.SampleGame());
            loop.Load();

            // Found by name: until the first frame they're still waiting to join the scene, where only Find looks.
            GameObject multiplayer = Scene.Active.Find("Multiplayer")!;
            multiplayer.GetComponent<MultiplayerManager>()!.ConnectToSteamOnStart = false;
            multiplayer.GetComponent<MainMenu>()!.OpenOnStart = false;
            var player = (Player)Scene.Active.Find("Player")!;

            // Straight into practice: land on the ground first.
            RunFrames(loop, 60);
            Vector3 start = player.Transform.Position;

            // Then walk forward for two seconds, shooting.
            SimulatedInput.PressKey(Key.W);
            for (int i = 0; i < 120; i++)
            {
                if (i % 20 == 0) SimulatedInput.PressButton(MouseButton.Left);
                if (i % 20 == 10) SimulatedInput.ReleaseButton(MouseButton.Left);
                RunFrames(loop, 1);
            }
            SimulatedInput.ReleaseKey(Key.W);
            RunFrames(loop, 30);

            Vector3 end = player.Transform.Position;
            float walked = Vector2.Distance(new Vector2(start.X, start.Z), new Vector2(end.X, end.Z));

            Assert.False(player.IsDestroyed);
            Assert.True(walked > 2f, $"Holding W for two seconds should walk somewhere, but went {walked} m ({start} to {end}).");
            Assert.InRange(end.Y, -0.1f, 0.5f);
        }

        [Fact]
        public void The_mouse_turns_the_way_it_moves_and_walking_guns_and_rockets_go_the_way_the_player_faces()
        {
            var loop = new GameLoop(new global::SampleGame.SampleGame());
            loop.Load();
            GameObject multiplayer = Scene.Active.Find("Multiplayer")!;
            multiplayer.GetComponent<MultiplayerManager>()!.ConnectToSteamOnStart = false;
            multiplayer.GetComponent<MainMenu>()!.OpenOnStart = false;
            var player = (Player)Scene.Active.Find("Player")!;
            RunFrames(loop, 60);

            // Moving the mouse right turns the view right.
            Transform eye = player.Camera.Transform;
            Vector3 right = eye.Right;
            SimulatedInput.MoveMouse(new Vector2(600f, 360f));
            RunFrames(loop, 1);
            SimulatedInput.MoveMouse(new Vector2(1400f, 360f));
            RunFrames(loop, 1);
            Assert.True(Vector3.Dot(eye.Forward, right) > 0.1f, $"Moving the mouse right should turn right: facing {eye.Forward}, right was {right}");

            // The gun is held to the right of the view and in front of it.
            Transform held = Assert.Single(eye.Children, part => part.GameObject.ActiveInHierarchy && string.Equals(part.GameObject.Name, player.Gun.Weapon.Name, StringComparison.OrdinalIgnoreCase));
            Vector3 gun = held.WorldPosition;
            Vector3 toGun = gun - eye.WorldPosition;
            Assert.True(Vector3.Dot(toGun, eye.Right) > 0.05f && Vector3.Dot(toGun, eye.Forward) > 0.1f, $"The gun should be ahead and to the right: {toGun}");

            // Holding W walks the way the player faces.
            Vector3 facing = Vector3.Normalize(eye.Forward with { Y = 0f });
            Vector3 start = player.Transform.Position;
            SimulatedInput.PressKey(Key.W);
            RunFrames(loop, 60);
            SimulatedInput.ReleaseKey(Key.W);
            Vector3 walked = player.Transform.Position - start;
            Assert.True(Vector3.Dot(walked, facing) > 1f, $"W should walk forward ({facing}), but went {walked}");

            // A rocket flies the way the view looks, nose first.
            player.Gun.Equip(Weapon.RocketLauncher, deploy: false);
            RunFrames(loop, 30);
            Vector3 aim = eye.Forward;
            Rocket? rocket = null;
            player.Gun.RocketFired += fired => rocket = fired;
            SimulatedInput.PressButton(MouseButton.Left);
            RunFrames(loop, 3);
            SimulatedInput.ReleaseButton(MouseButton.Left);
            Assert.NotNull(rocket);
            Assert.True(Vector3.Dot(Vector3.Normalize(rocket.Velocity), aim) > 0.9f, $"The rocket should fly where the view looks ({aim}), not {rocket.Velocity}");
            Vector3 flatAim = Vector3.Normalize(aim with { Y = 0f });
            Assert.True(Vector3.Dot(rocket.Transform.Forward, flatAim) > 0.9f, $"The rocket should point where it flies, not {rocket.Transform.Forward}");
        }

        private static void RunFrames(GameLoop loop, int frames)
        {
            for (int i = 0; i < frames; i++) loop.Update(1.0 / 60.0, 1280, 720, 720);
        }
    }
}
