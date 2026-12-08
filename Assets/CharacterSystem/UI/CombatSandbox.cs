using UnityEngine;
using UnityEngine.InputSystem;

namespace WorldEncounter.Characters
{
    [DisallowMultipleComponent]
    public sealed class CombatSandbox : MonoBehaviour
    {
        [SerializeField] private CharacterDefinition profile;
        [SerializeField] private Camera view;
        [SerializeField] private StatDefinition movementSpeed;
        [SerializeField] private StatDefinition health;
        [SerializeField] private StatDefinition mana;
        [SerializeField] private StatDefinition stamina;

        private Character character;
        private CharacterController controller;
        private CombatBody body;
        private CombatBody[] targets;
        private CharacterPanel panel;
        private float pitch, verticalVelocity;
        private CursorLockMode previousLock;
        private bool previousVisibility;

        public Character Character => character;
        public Camera View => view;
        public CombatBody Body => body;
        public CombatBody[] Targets => targets;

        private void Start()
        {
            if (profile == null || view == null)
            {
                Debug.LogError("CombatsAndPlayer : profil ou caméra de test manquant.", this);
                enabled = false;
                return;
            }

            previousLock = Cursor.lockState;
            previousVisibility = Cursor.visible;
            BuildArena();
            BuildPlayer();
            panel = gameObject.AddComponent<CharacterPanel>();
            panel.Initialize(this);
            panel.Toggle();
        }

        private void OnDisable()
        {
            if (panel == null) return;
            Cursor.lockState = previousLock;
            Cursor.visible = previousVisibility;
        }

        public void SetCursor(bool menu)
        {
            Cursor.lockState = menu ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = menu;
        }

        private void BuildPlayer()
        {
            var player = new GameObject("Personnage de test");
            player.SetActive(false);
            player.transform.SetParent(transform);
            player.transform.position = new Vector3(0f, 0.1f, -7f);

            controller = player.AddComponent<CharacterController>();
            controller.center = new Vector3(0f, 0.95f, 0f);
            controller.height = 1.9f;
            controller.radius = 0.38f;
            controller.minMoveDistance = 0f;

            character = player.AddComponent<Character>();
            body = player.AddComponent<CombatBody>();
            body.Configure(character, health);
            AbilityCaster caster = player.AddComponent<AbilityCaster>();
            character.Initialize(profile);

            view.transform.SetParent(player.transform, false);
            view.transform.localPosition = new Vector3(0f, 1.62f, 0f);
            view.transform.localRotation = Quaternion.identity;
            view.fieldOfView = 70f;
            view.nearClipPlane = 0.05f;
            caster.SetAimOrigin(view.transform);
            player.SetActive(true);
        }

        private void BuildArena()
        {
            Color ground = new Color(0.32f, 0.39f, 0.43f);
            Color wall = new Color(0.22f, 0.28f, 0.34f);
            Color marker = new Color(0.27f, 0.46f, 0.46f);
            Block("Sol", new Vector3(0, -0.3f, 0), new Vector3(26, 0.6f, 30), ground);
            Block("Mur nord", new Vector3(0, 1.5f, 15), new Vector3(26, 3f, 0.6f), wall);
            Block("Mur sud", new Vector3(0, 1.5f, -15), new Vector3(26, 3f, 0.6f), wall);
            Block("Mur ouest", new Vector3(-13, 1.5f, 0), new Vector3(0.6f, 3f, 30), wall);
            Block("Mur est", new Vector3(13, 1.5f, 0), new Vector3(0.6f, 3f, 30), wall);
            Block("Obstacle de collision", new Vector3(6, 1.2f, 1), new Vector3(2f, 2.4f, 3.2f), wall);
            Block("Plateforme pour la téléportation", new Vector3(-6, 0.25f, 2), new Vector3(4f, 0.5f, 5f), marker);

            targets = new CombatBody[3];
            for (int i = 0; i < targets.Length; i++)
            {
                Vector3 position = new Vector3((i - 1) * 2.5f, 1f, 2.5f);
                GameObject target = MakePrimitive("Mannequin " + (i + 1), PrimitiveType.Capsule,
                    position, new Vector3(0.86f, 1f, 0.86f), new Color(0.82f, 0.43f, 0.24f));
                targets[i] = target.AddComponent<CombatBody>();
            }

            for (int i = 0; i < 7; i++)
            {
                GameObject line = Block("Repère au sol", new Vector3(0, 0.012f, -11f + i * 3.5f),
                    new Vector3(11f, 0.02f, 0.05f), marker);
                line.GetComponent<Collider>().enabled = false;
            }
        }

        private GameObject Block(string label, Vector3 position, Vector3 scale, Color color) =>
            MakePrimitive(label, PrimitiveType.Cube, position, scale, color);

        private GameObject MakePrimitive(string label, PrimitiveType primitive, Vector3 position, Vector3 scale, Color color)
        {
            GameObject item = GameObject.CreatePrimitive(primitive);
            item.name = label;
            item.transform.SetParent(transform);
            item.transform.position = position;
            item.transform.localScale = scale;
            CharacterProjectile.Tint(item.GetComponent<Renderer>(), color);
            return item;
        }

        private void Update()
        {
            if (character == null) return;
            Recover(mana, 4f);
            Recover(stamina, 12f);

            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            bool menuKey = keyboard != null &&
                (keyboard.tabKey.wasPressedThisFrame || keyboard.iKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame);
            if (menuKey || mouse?.middleButton.wasPressedThisFrame == true)
                panel.Toggle();
            if (panel.IsOpen || keyboard == null) return;

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (mouse?.leftButton.wasPressedThisFrame == true) SetCursor(false);
                return;
            }

            if (keyboard.tKey.wasPressedThisFrame) TakeTestHit();
            if (keyboard.hKey.wasPressedThisFrame) Refill();
            panel.HandleShortcuts(keyboard);
            if (!body.IsAlive) return;

            if (mouse != null)
            {
                Vector2 look = mouse.delta.ReadValue() * 0.11f;
                character.transform.Rotate(Vector3.up, look.x);
                pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
                view.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
            if (character.Caster.IsBusy) return;

            var move = new Vector2(
                (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));
            move = Vector2.ClampMagnitude(move, 1f);
            float speed = movementSpeed == null ? 5f : character.State.Stats.Get(movementSpeed.Id);
            if (controller.isGrounded)
                verticalVelocity = keyboard.spaceKey.wasPressedThisFrame ? 6.2f : -2f;
            verticalVelocity -= 20f * Time.deltaTime;
            Vector3 direction = character.transform.right * move.x + character.transform.forward * move.y;
            controller.Move((direction * speed + Vector3.up * verticalVelocity) * Time.deltaTime);
        }

        private void Recover(StatDefinition stat, float rate)
        {
            if (stat == null || !body.IsAlive) return;
            ResourcePool resource = character.State.Resource(stat.Id);
            resource?.Set(resource.Current + rate * Time.deltaTime);
        }

        public void TakeTestHit() => body.Damage(20f);

        public void Refill()
        {
            body.ResetBody();
            foreach (ResourcePool resource in character.State.Resources.Values) resource.Fill();
            foreach (CombatBody target in targets) target.ResetBody();
        }
    }
}
