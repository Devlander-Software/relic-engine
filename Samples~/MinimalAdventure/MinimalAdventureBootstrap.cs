using System;
using UnityEngine;

namespace Devlander.RelicEngine.Samples.MinimalAdventure
{
    // The whole sample game. Add it to an empty GameObject in an empty scene and press Play, or use
    // Tools > Relic Engine > Samples > Play Minimal Adventure. Everything is built in code: the rooms (through a
    // RoomSession, which also slides the camera between them), a light, a player capsule, a key chest, a locked door and
    // a treasure chest. Before building, it runs the same reachability check as Tools > Relic Engine > Samples > Check
    // Minimal Adventure and logs the result.
    //
    // It sets RoomGrid.Current to the sample's 10 x 8 grid while it runs and puts the previous grid back when destroyed.
    public sealed class MinimalAdventureBootstrap : MonoBehaviour, IRoomFactory, IDoorHost
    {
        public const string MoveUp = "MoveUp", MoveDown = "MoveDown", MoveLeft = "MoveLeft", MoveRight = "MoveRight";
        public const string Interact = "Interact";

        const float Speed = 5f;
        const float Reach = 1.6f;

        static readonly Color FloorColor = new Color(0.36f, 0.46f, 0.32f);
        static readonly Color WallColor = new Color(0.45f, 0.45f, 0.5f);
        static readonly Color WoodColor = new Color(0.55f, 0.36f, 0.2f);
        static readonly Color LidColor = new Color(0.75f, 0.55f, 0.25f);
        static readonly Color DoorColor = new Color(0.4f, 0.22f, 0.12f);
        static readonly Color PlayerColor = new Color(0.25f, 0.55f, 0.95f);

        public InputBindings Controls { get; private set; }
        public Inventory Items { get; } = new Inventory(MinimalItems.Instance);
        public RoomSession Session { get; private set; }
        public MinimalPlayer Player { get; private set; }
        public CompletionReport Report { get; private set; }
        public string Message { get; private set; } = "Find the key.";
        public bool Won => Items.Has(MinimalItems.Treasure);

        MinimalWorld world;
        RoomGrid previousGrid;
        CharacterController body;
        string prompt;

        void Awake()
        {
            previousGrid = RoomGrid.Current;
            RoomGrid.Current = MinimalAdventureWorld.Grid;
            Controls = CreateControls();

            world = MinimalAdventureWorld.Build();
            Report = MinimalAdventureWorld.Check(world);
            if (Report.Completable) Debug.Log($"Minimal Adventure is {Report}");
            else Debug.LogError($"Minimal Adventure is {Report}");

            if (FindAnyObjectByType<Light>() == null)
            {
                var sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.rotation = Quaternion.Euler(55f, -35f, 0f);
            }

            var cam = Camera.main != null ? Camera.main : new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            Player = CreatePlayer();
            Session = new RoomSession(this, CameraRig.Create(cam));
            Session.RoomEntered += (left, entered) => PlacePlayer(Session.EntryPosition);
            Session.Build(world);
            Session.WarpToStart(world);
        }

        void Update()
        {
            Session.Tick(Time.deltaTime);
            Move(Controls.GetMoveVector(MoveLeft, MoveRight, MoveDown, MoveUp), Time.deltaTime);
            if (Controls.WasPressed(Interact)) TryInteract();
            Session.TakeExit(Player.transform.position);
            prompt = Nearest<IPrompt>()?.Prompt;
        }

        void OnDestroy()
        {
            Session?.Clear();
            MinimalAdventureWorld.Destroy(world);
            if (previousGrid != null) RoomGrid.Current = previousGrid;
        }

        void OnGUI()
        {
            string move = Controls.GetMoveLabel(MoveUp, MoveDown, MoveLeft, MoveRight);
            string use = Controls.GetCombinedLabel(Interact, includeGamepad: true);
            GUI.Label(new Rect(12f, 10f, 800f, 24f), $"Key: {Items.Count(MinimalItems.Key)}    Treasure: {(Won ? "found!" : "not yet")}");
            GUI.Label(new Rect(12f, 32f, 800f, 24f), $"Move: {move} or the left stick    Use: {use}");
            if (!string.IsNullOrEmpty(prompt)) GUI.Label(new Rect(12f, Screen.height - 56f, 800f, 24f), prompt);
            GUI.Label(new Rect(12f, Screen.height - 32f, 800f, 24f), Message);
        }

        // Walks the player: x east, y north, at most one unit of direction.
        public void Move(Vector2 direction, float dt)
        {
            if (direction.sqrMagnitude > 1f) direction.Normalize();
            body.Move(new Vector3(direction.x, 0f, direction.y) * (Speed * dt));
        }

        // Puts the player on the floor at a world position, such as where a room was entered.
        public void PlacePlayer(Vector3 floorPosition)
        {
            body.enabled = false;   // an enabled CharacterController would hold its old position
            Player.transform.position = new Vector3(floorPosition.x, body.height / 2f, floorPosition.z);
            body.enabled = true;
        }

        // Uses the nearest door or chest within reach. True if something happened.
        public bool TryInteract()
        {
            var target = Nearest<IInteractable>();
            return target != null && target.Interact(Player);
        }

        // A chest's reward.
        public void Give(int item)
        {
            Items.Add(item);
            Message = item == MinimalItems.Treasure
                ? "You found the treasure! The reachability check said you could."
                : $"You got the {MinimalItems.Name(item)}. Try the door to the east.";
        }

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

        MinimalPlayer CreatePlayer()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "Player";
            DestroyImmediate(go.GetComponent<Collider>());   // the CharacterController is its collider
            go.GetComponent<Renderer>().material.color = PlayerColor;
            body = go.AddComponent<CharacterController>();
            body.radius = 0.4f;
            body.height = 2f;
            return go.AddComponent<MinimalPlayer>();
        }

        T Nearest<T>() where T : class
        {
            if (Player == null) return null;
            Vector3 at = Player.transform.position;
            T best = null;
            float bestDistance = float.MaxValue;
            foreach (var hit in Physics.OverlapSphere(at, Reach))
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

        // IRoomFactory: what each tile looks like. The session has already placed room.Root at the room's centre.
        void IRoomFactory.Build(RoomInstance room)
        {
            var grid = RoomGrid.Current;
            var root = room.Root.transform;
            Shape(root, "Floor", new Vector3(0f, -0.05f, 0f), new Vector3(grid.RoomWidth, 0.1f, grid.RoomDepth), FloorColor, solid: false);

            for (int c = 0; c < grid.Cols; c++)
            {
                for (int r = 0; r < grid.Rows; r++)
                {
                    char tile = room.Def.At(c, r);
                    Vector3 at = grid.TileCenter(c, r);
                    if (tile == RoomDefBase.Wall)
                    {
                        Shape(root, "Wall", at + Vector3.up * (grid.TileSize / 2f), Vector3.one * grid.TileSize, WallColor, solid: true);
                    }
                    else if (MinimalRoom.ItemIn(tile) != Inventory.NoItem)
                    {
                        CreateChest(root, at, MinimalRoom.ItemIn(tile));
                    }
                }
            }

            // A door fills both tiles of its doorway, so make one per side rather than one per tile.
            foreach (RoomDefBase.Side side in Enum.GetValues(typeof(RoomDefBase.Side)))
            {
                if (room.Def.TryGetDoor(side, out char door) && door == RoomDefBase.LockedDoor)
                {
                    Door.Create(root, DoorKind.Locked, side, this, 0,
                        build => Shape(build.Model, "Planks", new Vector3(0f, build.TileSize / 2f, 0f), build.Size, DoorColor, solid: false));
                }
            }
        }

        void CreateChest(Transform root, Vector3 at, int item)
        {
            var chest = new GameObject("Chest").transform;
            chest.SetParent(root, false);
            chest.localPosition = at;
            Shape(chest, "Base", new Vector3(0f, 0.3f, 0f), new Vector3(1f, 0.6f, 0.8f), WoodColor, solid: true);
            var hinge = new GameObject("Hinge").transform;
            hinge.SetParent(chest, false);
            hinge.localPosition = new Vector3(0f, 0.6f, 0.4f);   // the top of the back edge
            Shape(hinge, "Lid", new Vector3(0f, 0.1f, -0.4f), new Vector3(1.05f, 0.2f, 0.85f), LidColor, solid: false);
            chest.gameObject.AddComponent<MinimalChest>().Setup(this, item, hinge);
        }

        static void Shape(Transform parent, string name, Vector3 localPosition, Vector3 size, Color color, bool solid)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            if (!solid) DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().material.color = color;
        }

        // The interact key as the HUD shows it ("E"), which follows any remapping.
        public string InteractLabel => Controls.GetLabel(Interact);

        // IDoorHost: what a locked door asks of the game.
        string IDoorHost.PromptFor(DoorKind kind) => Items.Has(MinimalItems.Key) ? $"{InteractLabel}: Unlock" : "Locked: find the key";

        bool IDoorHost.IsShutterClosed(Transform roomRoot) => false;

        bool IDoorHost.TryUnlock(DoorKind kind)
        {
            if (kind == DoorKind.Locked && Items.Remove(MinimalItems.Key)) return true;
            Message = "Locked. A chest in this room holds the key.";
            return false;
        }

        void IDoorHost.ShutterMoved(Door door, bool closed)
        {
        }

        void IDoorHost.Opened(Door door) => Message = "The door swings open.";
    }
}
