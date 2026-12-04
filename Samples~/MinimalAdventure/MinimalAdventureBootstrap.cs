using System.Collections.Generic;
using UnityEngine;

namespace Devlander.RelicEngine.Samples.MinimalAdventure
{
    // The whole sample game. Add it to an empty GameObject in an empty scene and press Play, or use
    // Tools > Relic Engine > Samples > Play Minimal Adventure (or Continue Minimal Adventure). Everything is built in code:
    // the rooms (through a RoomSession, which also slides the camera between them, and RoomBuildPipeline), a light, a
    // player capsule, a key chest, a locked door and a treasure chest. Before building, it runs the same check as
    // Tools > Relic Engine > Samples > Check Minimal Adventure and logs the result.
    //
    // It saves every time a room is entered (MinimalSaves): the items held, the opened chests and unlocked doors
    // (Persistent ids, with this component as Persistent.Host), the room, and the time played. With continueSave set it
    // loads that save instead of starting over.
    //
    // It sets RoomGrid.Current to the sample's 10 x 8 grid while it runs and puts the previous grid back when destroyed.
    public sealed class MinimalAdventureBootstrap : MonoBehaviour, IRoomFactory, IDoorHost, IChestOwner, IPersistenceHost
    {
        public const string MoveUp = "MoveUp", MoveDown = "MoveDown", MoveLeft = "MoveLeft", MoveRight = "MoveRight";
        public const string Interact = "Interact";

        const float Speed = 5f;
        const float Reach = 1.6f;

        static readonly Color FloorColor = new Color(0.36f, 0.46f, 0.32f);
        static readonly Color PlayerColor = new Color(0.25f, 0.55f, 0.95f);

        [Tooltip("Load the sample's save when play starts instead of starting over. Continue Minimal Adventure sets it.")]
        public bool continueSave;

        public InputBindings Controls { get; private set; }
        public Inventory Items { get; } = new Inventory(MinimalItems.Instance);
        public RoomSession Session { get; private set; }
        public MinimalPlayer Player { get; private set; }
        public CompletionReport Report { get; private set; }
        public string Message { get; private set; } = "Find the key.";
        public float SecondsPlayed { get; private set; }
        public bool Won => Items.Has(MinimalItems.Treasure);

        readonly HashSet<string> done = new HashSet<string>();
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
            if (Report.Passed) Debug.Log($"Minimal Adventure is {Report}");
            else Debug.LogError($"Minimal Adventure is {Report}");

            if (FindAnyObjectByType<Light>() == null)
            {
                var sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.rotation = Quaternion.Euler(55f, -35f, 0f);
            }

            var cam = Camera.main != null ? Camera.main : new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            Player = CreatePlayer();
            Persistent.Host = this;   // chests and doors report here when they're opened
            Session = new RoomSession(this, CameraRig.Create(cam));
            Session.RoomEntered += (left, entered) =>
            {
                PlacePlayer(Session.EntryPosition);
                SaveNow();
            };
            Session.Build(world);
            if (!continueSave || !TryContinue()) StartNew();
        }

        void Start()
        {
            // Persistent.Host is one static. Claim it again in case a game in the same project boots itself in every scene
            // and set it in its own Awake, after this one; otherwise opened chests and doors would be reported to that game.
            Persistent.Host = this;
        }

        void Update()
        {
            SecondsPlayed += Time.deltaTime;
            Session.Tick(Time.deltaTime);
            Move(Controls.GetMoveVector(MoveLeft, MoveRight, MoveDown, MoveUp), Time.deltaTime);
            if (Controls.WasPressed(Interact)) TryInteract();
            Session.TakeExit(Player.transform.position);
            prompt = Nearest<IPrompt>()?.Prompt;
        }

        void OnDestroy()
        {
            if (ReferenceEquals(Persistent.Host, this)) Persistent.Host = null;
            Session?.Clear();
            MinimalAdventureWorld.Destroy(world);
            if (previousGrid != null) RoomGrid.Current = previousGrid;
        }

        void OnGUI()
        {
            string move = Controls.GetMoveLabel(MoveUp, MoveDown, MoveLeft, MoveRight);
            string use = Controls.GetCombinedLabel(Interact, includeGamepad: true);
            int seconds = Mathf.FloorToInt(SecondsPlayed);
            GUI.Label(new Rect(12f, 10f, 800f, 24f),
                $"Key: {Items.Count(MinimalItems.Key)}    Treasure: {(Won ? "found!" : "not yet")}    Time: {seconds / 60}:{seconds % 60:00}");
            GUI.Label(new Rect(12f, 32f, 800f, 24f), $"Move: {move} or the left stick    Use: {use}    Saves each time you enter a room");
            if (!string.IsNullOrEmpty(prompt)) GUI.Label(new Rect(12f, Screen.height - 56f, 800f, 24f), prompt);
            GUI.Label(new Rect(12f, Screen.height - 32f, 800f, 24f), Message);
        }

        // A new game: nothing held, nothing opened, in the start room. Entering it writes the save.
        public void StartNew()
        {
            Items.Clear();
            done.Clear();
            SecondsPlayed = 0f;
            Message = "Find the key.";
            Session.WarpToStart(world);
        }

        // Loads the sample's save into the freshly built rooms: the items, the opened chests and unlocked doors
        // (Persistent.RestoreAll), the time played and the room it was saved in. False when there's no save.
        public bool TryContinue()
        {
            var save = MinimalSaves.Load();
            if (save == null) return false;

            Items.RestoreState(save);
            done.Clear();
            if (save.done != null) done.UnionWith(save.done);
            Persistent.RestoreAll(RoomRoots(), done);
            SecondsPlayed = save.secondsPlayed;
            Message = Won ? "Welcome back. You already found the treasure."
                : Items.Has(MinimalItems.Key) ? "Welcome back. You have the key." : "Welcome back. Find the key.";
            if (!Session.TryEnter(save.room)) Session.WarpToStart(world);
            return true;
        }

        // Saves the items, what's done (opened chests, unlocked doors), the room and the time played. Called each time a
        // room is entered, so Continue starts at the last room's entrance.
        public void SaveNow()
        {
            var save = new MinimalSave { secondsPlayed = SecondsPlayed };
            Items.CaptureState(save);
            save.done = new List<string>(done);
            save.room = Session.CurrentRef();
            save.stairsBack = Session.SaveStairs();
            MinimalSaves.Save(save);
        }

        IEnumerable<GameObject> RoomRoots()
        {
            foreach (var room in Session.AllRooms) yield return room.Root;
        }

        // IPersistenceHost: chests and doors mark their ids done here when opened.
        void IPersistenceHost.MarkDone(string id) => done.Add(id);
        bool IPersistenceHost.IsDone(string id) => done.Contains(id);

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

        // IChestOwner: a chest's reward.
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

        // IRoomFactory: the session has already placed room.Root at the room's centre. A floor slab, then every tile and
        // door through RoomBuildPipeline (MinimalAdventureWorld.BuildRoom), which gives chests and locked doors their
        // Persistent ids.
        void IRoomFactory.Build(RoomInstance room)
        {
            var grid = RoomGrid.Current;
            var root = room.Root.transform;
            MinimalAdventureWorld.Shape(root, "Floor", new Vector3(0f, -0.05f, 0f), new Vector3(grid.RoomWidth, 0.1f, grid.RoomDepth), FloorColor, solid: false);
            MinimalAdventureWorld.BuildRoom(room.World, room.Def, root, this, this);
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
