using System.Reflection;
using Godot;
using Engine = twodog.Engine;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            var path = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .Single(a => a.Key == "GameProjectDir").Value!;
            bool smoke = args is ["--smoke-furryjam1", ..];
            string[] options = smoke
                ? ["--audio-driver", "Dummy", "--fixed-fps", "60", .. args[1..]]
                : args;
            var engine = new Engine("WholeGame", path: path, args: options) { CaptureErrors = smoke };
            using (engine)
            {
                engine.Start();
                if (smoke)
                    PlayGame(engine);
                else
                {
                    Console.WriteLine($"Running {engine.Tree.CurrentScene?.GetType().FullName} from {path}");
                    while (engine.Update()) { }
                }
            }
            if (smoke)
            {
                var errors = engine.Errors.Drain().Where(e => e.Type != twodog.GodotErrorType.Warning).ToArray();
                if (errors.Length > 0)
                    throw new InvalidOperationException(string.Join(System.Environment.NewLine, errors.Select(e => e.ToString())));
                Console.WriteLine("PASS compiled game through credits and return to menu, clean shutdown");
            }
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }

    // Send movement through the viewport and wait for each cutscene to hand control back.
    static void PlayGame(Engine engine)
    {
        (string Level, string Player, string Keys)[] routes =
        [
            ("LevelHome", "Blox", "AWWDAWDWWWW"),
            ("LevelPool", "Blox", "SAAWDD"),
            ("LevelHeart", "Blox", "DDDDDWDWDSDD"),
            ("LevelHeart", "Blitty", "ASASSDWWWAAAAA"),
            ("LevelBar", "Blitty", "WDDDDWWAAASDSD"),
            ("LevelEnd", "", "DDS"),
        ];
        const string menuType = "WholeGame.Compiled.MainMenuScene";
        var root = engine.Tree.Root;
        var manager = root.GetNode<Node>("LevelManager");
        var menu = engine.Tree.CurrentScene;
        if (menu?.GetType().FullName != menuType)
            throw new InvalidOperationException($"Expected compiled main menu, got {menu?.GetType()}.");

        int stage = 0, tick = 0, moves = 0;
        bool mailbox = false, credits = false;
        for (int frame = 0; frame < 18000 && engine.Update(); frame++)
        {
            if (frame == 151)
            {
                var button = menu.GetNode<Button>("%NewGameButton");
                if (button.Disabled) throw new InvalidOperationException("New Game is disabled.");
                button.EmitSignal(Button.SignalName.Pressed);
            }

            if (credits && engine.Tree.CurrentScene?.GetType().FullName == menuType && engine.Tree.CurrentScene != menu)
                return;
            if (manager.Get("current").AsGodotObject() is not Node level) continue;
            if (stage == routes.Length)
            {
                credits |= level.GetNode<Control>("%ThankYou").Visible;
                continue;
            }

            if (level.GetType().Name == "LevelHome") moves = level.Get("moves").AsInt32();
            var (name, player, keys) = routes[stage];
            if (level.GetType().FullName != "WholeGame.Compiled." + name || !level.Get("playing").AsBool())
                continue;
            if (player.Length > 0 && (level.Get("player").AsGodotObject() as Node)?.Name != player)
                continue;
            if (tick == 0) Console.WriteLine($"Frame {frame} playing {name} {player}");
            if (stage == 0) mailbox |= level.GetNode<Control>("%Step3").Visible;
            if (stage == 1 && (!mailbox || moves != 11)) throw new InvalidOperationException("Home tutorial did not advance.");

            int input = tick++ - 90;
            if (input < 0 || input % 40 >= 2) continue;
            var key = (Key)keys[input / 40];
            root.PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = input % 40 == 0 }, true);
            if (input / 40 == keys.Length - 1 && input % 40 == 1)
            {
                stage++;
                tick = 0;
            }
        }
        throw new InvalidOperationException($"Playthrough stopped after {stage} routes (tick={tick}, credits={credits}).");
    }
}
