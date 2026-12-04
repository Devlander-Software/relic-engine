using UnityEngine;

namespace Devlander.RelicEngine.Samples.MinimalAdventure2D
{
    // The whole 2D sample. Add it to an empty GameObject in an empty scene and press Play, or use
    // Tools > Relic Engine > Samples > Play Minimal Adventure 2D. Everything is built in code on the XY plane: the rooms
    // (a RoomSession with an orthographic CameraRig that fits each room and slides between them), sprites made from a
    // white square, 2D colliders, a player moved by a Rigidbody2D, a key chest, a locked door and a treasure chest. Before
    // building, it runs the same check as Tools > Relic Engine > Samples > Check Minimal Adventure 2D and logs the result.
    //
    // It sets RoomGrid.Current to the sample's XY grid while it runs and puts the previous grid back when destroyed.
    public sealed class Adventure2DBootstrap : MonoBehaviour, IRoomFactory, IDoorHost, IChestOwner
    {
        public const string MoveUp = "MoveUp", MoveDown = "MoveDown", MoveLeft = "MoveLeft", MoveRight = "MoveRight";
        public const string Interact = "Interact";

        const float Reach = 1.2f;

        static readonly Color FloorColor = new Color(0.36f, 0.46f, 0.32f);
        static readonly Color PlayerColor = new Color(0.25f, 0.55f, 0.95f);

        public InputBindings Controls { get; private set; }
        public Inventory Items { get; } = new Inventory(Items2D.Instance);
        public RoomSession Session { get; private set; }
        public CameraRig Rig { get; private set; }
        public Player2D Player { get; private set; }
        public Report2D Report { get; private set; }
        public string Message { get; private set; } = "Find the key.";
        public bool Won => Items.Has(Items2D.Treasure);

        World2D world;
        RoomGrid previousGrid;
        string prompt;

        void Awake()
        {
            previousGrid = RoomGrid.Current;
            RoomGrid.Current = Adventure2DWorld.Grid;
            Controls = CreateControls();

            world = Adventure2DWorld.Build();
            Report = Adventure2DWorld.Check(world);
            if (Report.Passed) Debug.Log($"Minimal Adventure 2D is {Report}");
            else Debug.LogError($"Minimal Adventure 2D is {Report}");

            var cam = Camera.main != null ? Camera.main : new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            // An orthographic size of 0 fits the whole room, and is fitted again on every room entered. On the XY plane
            // the rig faces the room head-on along +Z, north up.
            Rig = CameraRig.Create(cam, new CameraRigSettings { Orthographic = true, OrthographicSize = 0f, NearClip = 0.1f, FarClip = 100f });
            Player = CreatePlayer();
            Session = new RoomSession(this, Rig);
            Session.RoomEntered += (left, entered) => Player.Place(Session.EntryPosition);
            Session.Build(world);
            Session.WarpToStart(world);
        }

        void Update()
        {
            Session.Tick(Time.deltaTime);
            Player.Move(Controls.GetMoveVector(MoveLeft, MoveRight, MoveDown, MoveUp));
            if (Controls.WasPressed(Interact)) TryInteract();
            Session.TakeExit(Player.transform.position);
            prompt = Nearest<IPrompt>()?.Prompt;
        }

        void OnDestroy()
        {
            Session?.Clear();
            Adventure2DWorld.Destroy(world);
            if (previousGrid != null) RoomGrid.Current = previousGrid;
        }

        void OnGUI()
        {
            string move = Controls.GetMoveLabel(MoveUp, MoveDown, MoveLeft, MoveRight);
            string use = Controls.GetCombinedLabel(Interact, includeGamepad: true);
            GUI.Label(new Rect(12f, 10f, 800f, 24f), $"Key: {Items.Count(Items2D.Key)}    Treasure: {(Won ? "found!" : "not yet")}");
            GUI.Label(new Rect(12f, 32f, 800f, 24f), $"Move: {move} or the left stick    Use: {use}");
            if (!string.IsNullOrEmpty(prompt)) GUI.Label(new Rect(12f, Screen.height - 56f, 800f, 24f), prompt);
            GUI.Label(new Rect(12f, Screen.height - 32f, 800f, 24f), Message);
        }

        // Uses the nearest door or chest within reach. True if something happened.
        public bool TryInteract()
        {
            var target = Nearest<IInteractable>();
            return target != null && target.Interact(Player);
        }

        // IChestOwner: a chest's reward.
        public void Give(int item)
        {
            Items.Add(item);
            Message = item == Items2D.Treasure
                ? "You found the treasure! The reachability check said you could."
                : $"You got the {Items2D.Name(item)}. Try the door to the east.";
        }

        // The interact key as the HUD shows it ("E"), which follows any remapping.
        public string InteractLabel => Controls.GetLabel(Interact);

        static InputBindings CreateControls()
        {
            // Reads the legacy Input Manager or the Input System, whichever the project uses.
            var controls = new InputBindings();
            controls.RegisterDefault(MoveUp, KeyCode.W, KeyCode.UpArrow);
            controls.RegisterDefault(MoveDown, KeyCode.S, KeyCode.DownArrow);
            controls.RegisterDefault(MoveLeft, KeyCode.A, KeyCode.LeftArrow);
            controls.RegisterDefault(MoveRight, KeyCode.D, KeyCode.RightArrow);
            controls.RegisterDefault(Interact, KeyCode.E, KeyCode.Space, KeyCode.JoystickButton0);
            return controls;
        }

        // A blue square with a round 2D collider and a Rigidbody2D, drawn above everything else.
        static Player2D CreatePlayer()
        {
            var sprite = Adventure2DWorld.Tile(null, "Player", Vector3.zero, new Vector2(0.7f, 0.7f), PlayerColor, 5, solid: false);
            var go = sprite.gameObject;
            go.AddComponent<Rigidbody2D>();
            go.AddComponent<CircleCollider2D>().radius = 0.5f;   // in the sprite's units: 0.35 world units across the scale
            return go.AddComponent<Player2D>();
        }

        T Nearest<T>() where T : class
        {
            if (Player == null) return null;
            Vector2 at = Player.transform.position;
            T best = null;
            float bestDistance = float.MaxValue;
            foreach (var hit in Physics2D.OverlapCircleAll(at, Reach))
            {
                var candidate = hit.GetComponentInParent<T>();
                if (candidate == null) continue;
                float distance = (hit.ClosestPoint(at) - at).sqrMagnitude;
                if (distance < bestDistance)
                {
                    best = candidate;
                    bestDistance = distance;
                }
            }

            return best;
        }

        // IRoomFactory: the session has already placed room.Root at the room's centre, on the XY plane. A floor sprite,
        // then every tile and door through RoomBuildPipeline (Adventure2DWorld.BuildRoom).
        void IRoomFactory.Build(RoomInstance room)
        {
            var grid = RoomGrid.Current;
            var root = room.Root.transform;
            Adventure2DWorld.Tile(root, "Floor", Vector3.zero, new Vector2(grid.RoomWidth, grid.RoomDepth), FloorColor, -10, solid: false);
            Adventure2DWorld.BuildRoom(room.World, room.Def, root, this, this);
        }

        // IDoorHost: what a locked door asks of the game.
        string IDoorHost.PromptFor(DoorKind kind) => Items.Has(Items2D.Key) ? $"{InteractLabel}: Unlock" : "Locked: find the key";

        bool IDoorHost.IsShutterClosed(Transform roomRoot) => false;

        bool IDoorHost.TryUnlock(DoorKind kind)
        {
            if (kind == DoorKind.Locked && Items.Remove(Items2D.Key)) return true;
            Message = "Locked. A chest in this room holds the key.";
            return false;
        }

        void IDoorHost.ShutterMoved(Door door, bool closed)
        {
        }

        void IDoorHost.Opened(Door door) => Message = "The door swings open.";
    }
}
