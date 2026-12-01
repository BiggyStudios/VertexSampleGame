using System.Numerics;

using Vertex;
using Vertex.Input;
using Vertex.Physics;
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

        /// <summary>The game, practising alone, with the player landed.</summary>
        private static (GameLoop Loop, Player Player, MultiplayerManager Multiplayer) Practise()
        {
            var loop = new GameLoop(new global::SampleGame.SampleGame());
            loop.Load();
            GameObject multiplayer = Scene.Active.Find("Multiplayer")!;
            var manager = multiplayer.GetComponent<MultiplayerManager>()!;
            manager.ConnectToSteamOnStart = false;
            multiplayer.GetComponent<MainMenu>()!.OpenOnStart = false;
            var player = (Player)Scene.Active.Find("Player")!;
            RunFrames(loop, 60);
            return (loop, player, manager);
        }

        private static float YawTowards(Vector3 from, Vector3 to) => MathF.Atan2(to.X - from.X, to.Z - from.Z) * 180f / MathF.PI;

        [Fact]
        public void The_lookout_pad_throws_you_onto_the_lookout_when_you_face_it()
        {
            (GameLoop loop, Player player, _) = Practise();
            Vector3 pad = Scene.Active.Find("Lookout Pad")!.Transform.WorldPosition;
            Vector3 lookout = Scene.Active.Find("Lookout")!.Transform.WorldPosition + new Vector3(0f, 3f, 0f);

            player.Teleport(pad + new Vector3(0f, 0.2f, 0f), YawTowards(pad, lookout));
            RunFrames(loop, 300);
            Vector3 at = player.Transform.WorldPosition;
            Assert.True(Vector2.Distance(new Vector2(at.X, at.Z), new Vector2(lookout.X, lookout.Z)) < 2.5f && at.Y > lookout.Y - 0.5f,
                $"The pad should throw the player onto the lookout at {lookout}, but they're at {at}");
        }

        [Fact]
        public void Every_surf_booster_points_down_its_ramp()
        {
            Practise();
            var boosters = Scene.Active.FindComponents<SurfBooster>().ToList();
            Assert.NotEmpty(boosters);
            foreach (SurfBooster booster in boosters)
            {
                Vector3 at = booster.Transform.WorldPosition;
                Vector3 along = Vector3.Normalize(booster.Transform.Forward with { Y = 0f });
                // Rays from just over the ridge, so roofs over a ramp aren't in the way, and a little to each side of it: one
                // straight down its sharp top can slip between the two faces.
                Vector3 over = booster.Transform.Up * (MapBuilder.RampHeight + 1f);
                Vector3 side = booster.Transform.Right * 1.5f;
                float behind = MathF.Max(RidgeHeight(booster, at + over - along * 3f - side), RidgeHeight(booster, at + over - along * 3f + side));
                float ahead = MathF.Max(RidgeHeight(booster, at + over + along * 3f - side), RidgeHeight(booster, at + over + along * 3f + side));
                Assert.True(ahead < behind - 0.05f, $"{booster.GameObject.Name} on {booster.Transform.Parent?.GameObject.Name} at {at} should point downhill: {behind:0.00} behind, {ahead:0.00} ahead");
            }

            static float RidgeHeight(SurfBooster booster, Vector3 point)
            {
                Assert.True(Scene.Active.Physics.Raycast(point, -Vector3.UnitY, 20f, out RaycastHit hit), $"No ramp under {point}");
                Assert.True(hit.Collider.Transform == booster.Transform.Parent, $"Expected {booster.Transform.Parent?.GameObject.Name} under {point}, found {hit.Collider.GameObject.Name}");
                return hit.Point.Y;
            }
        }

        [Fact]
        public void The_grapple_rope_runs_from_the_player_to_the_point_and_holds_them_on_it()
        {
            (GameLoop loop, Player player, _) = Practise();
            GrapplePoint point = Scene.Active.FindComponents<GrapplePoint>().First();
            player.Teleport(point.Position + new Vector3(8f, -6f, 0f), 0f);
            RunFrames(loop, 1);
            player.Grapple.Hook(point);
            float length = player.Grapple.RopeLength;

            for (int i = 0; i < 60; i++)
            {
                RunFrames(loop, 1);
                Assert.True(Vector3.Distance(player.Grapple.TiePosition, point.Position) < length + 0.3f, "The rope should hold the player on it");
            }

            Transform rope = Scene.Active.Find("Grapple Rope")!.Transform;
            Vector3 toPoint = point.Position - rope.WorldPosition;
            Assert.True(Vector3.Dot(Vector3.Normalize(toPoint), rope.Forward) is > 0.95f or < -0.95f, $"The rope should lie along the line to the point: {rope.Forward}, {toPoint}");
            Assert.True(Vector3.Distance(point.Position, rope.WorldPosition) < length * 0.6f, "The rope's middle should be between the player and the point");
        }

        [Fact]
        public void A_bot_faces_the_way_its_player_did_with_its_gun_ahead_on_the_right()
        {
            (GameLoop loop, Player player, _) = Practise();
            player.Teleport(player.Transform.WorldPosition, 60f);
            RunFrames(loop, 2);
            Vector3 facing = Vector3.Normalize(player.Transform.Forward with { Y = 0f });
            // As the host puts one down: where the player stands, facing their way.
            var bot = new Bot(1, player.Transform.WorldPosition, player.Yaw, Player.MaxHealth, player);
            player.Teleport(player.Transform.WorldPosition + facing * -6f, 60f);
            RunFrames(loop, 30);

            Assert.True(Vector3.Dot(bot.Transform.Forward, facing) > 0.98f, $"The bot should face {facing}, not {bot.Transform.Forward}");
            Vector3 muzzle = Assert.Single(bot.Transform.Children.SelectMany(Under), t => t.GameObject.Name == "Muzzle" && t.GameObject.ActiveInHierarchy).WorldPosition;
            Vector3 toMuzzle = muzzle - bot.Transform.WorldPosition;
            Assert.True(Vector3.Dot(toMuzzle, facing) > 0.2f && Vector3.Dot(toMuzzle, bot.Transform.Right) > 0.1f, $"Its gun should point ahead on its right: {toMuzzle}");

            static IEnumerable<Transform> Under(Transform t) => t.Children.SelectMany(Under).Prepend(t);
        }

        [Fact]
        public void The_mouse_turns_the_way_it_moves_and_walking_guns_and_rockets_go_the_way_the_player_faces()
        {
            (GameLoop loop, Player player, _) = Practise();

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
