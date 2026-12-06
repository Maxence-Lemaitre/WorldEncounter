using EasyTerrain.Procedural;
using EasyTerrain.Voxel;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Joueur prototype à la première personne (CharacterController, nouveau Input System).
/// ZQSD/WASD : marcher · Maj : sprint · Espace : sauter · Souris : regarder
/// F : mode vol (Espace = monter, Ctrl = descendre) · Échap : libérer la souris.
/// Au démarrage, attend que les chunks autour soient générés avant de lâcher le joueur.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public sealed class PrototypePlayer : MonoBehaviour
{
    [SerializeField] private Transform cameraPivot;
    [SerializeField] private ProceduralTerrainStreamer streamer;
    [Tooltip("Optionnel : mode VoxelWorld (prioritaire si renseigné).")]
    [SerializeField] private VoxelWorldStreamer voxelStreamer;

    [Header("Déplacement")]
    [SerializeField] private float walkSpeed = 5f;
    [SerializeField] private float sprintSpeed = 10f;
    [SerializeField] private float flySpeed = 30f;
    [SerializeField] private float jumpHeight = 1.2f;
    [SerializeField] private float gravity = -20f;
    [Tooltip("Molette de la souris : ajuste le multiplicateur de vitesse en jeu.")]
    [SerializeField] private float speedMultiplier = 1f;
    [SerializeField] private float minMultiplier = 0.1f;
    [SerializeField] private float maxMultiplier = 20f;

    [Header("Souris")]
    [SerializeField] private float lookSensitivity = 0.1f;

    [Header("Spawn")]
    [SerializeField] private float spawnHeightAboveGround = 3f;
    [SerializeField] private int readyRadiusChunks = 1;
    [Tooltip("Mode procédural : le joueur apparaît sur terre ferme, au moins cette hauteur (m) au-dessus de la mer et hors de toute rivière ou lac.")]
    [SerializeField] private float minSpawnAboveSea = 4f;
    [Tooltip("Distance maximale (m) de recherche d'une terre ferme autour du point de départ.")]
    [SerializeField] private float spawnSearchRadius = 8000f;

    private CharacterController _cc;
    private float _pitch, _verticalVelocity;
    private bool _flying, _released, _spawnResolved;

    private void Awake()
    {
        _cc = GetComponent<CharacterController>();
        if (voxelStreamer == null) voxelStreamer = FindAnyObjectByType<VoxelWorldStreamer>();
        if (voxelStreamer == null && streamer == null) streamer = FindAnyObjectByType<ProceduralTerrainStreamer>();
        if (cameraPivot == null && Camera.main != null) cameraPivot = Camera.main.transform;
    }

    private void OnEnable()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        _cc.enabled = false; // figé jusqu'à ce que le terrain soit prêt
        _released = false;
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (kb == null || mouse == null) return;

        if (kb.escapeKey.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        else if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
        { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }

        if (!_released) { TryRelease(); return; }

        Look(mouse);

        float scroll = mouse.scroll.ReadValue().y;
        if (scroll != 0f)
            speedMultiplier = Mathf.Clamp(speedMultiplier * Mathf.Pow(1.15f, Mathf.Sign(scroll)), minMultiplier, maxMultiplier);
        if (kb.rKey.wasPressedThisFrame) speedMultiplier = 1f;

        if (kb.fKey.wasPressedThisFrame) { _flying = !_flying; _verticalVelocity = 0f; }

        // Filet de sécurité : sous le relief (collider simple face), on remonte à la surface.
        if (voxelStreamer != null && voxelStreamer.isActiveAndEnabled && transform.position.y < voxelStreamer.SampleHeight(transform.position.x, transform.position.z) - 15f)
        {
            _cc.enabled = false;
            _released = false;
            _verticalVelocity = 0f;
            return;
        }

        // Mode voxel : on ne tombe pas dans un chunk dont le collider n est pas encore cuit.
        if (!_flying && voxelStreamer != null && voxelStreamer.isActiveAndEnabled && !voxelStreamer.IsAreaReady(transform.position, 0))
        {
            _verticalVelocity = 0f;
            return;
        }

        float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
        float z = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
        Vector3 move = transform.right * x + transform.forward * z;
        if (move.sqrMagnitude > 1f) move.Normalize();

        if (_flying)
        {
            float up = (kb.spaceKey.isPressed ? 1f : 0f) - (kb.leftCtrlKey.isPressed ? 1f : 0f);
            Vector3 dir = cameraPivot != null ? cameraPivot.forward * z + transform.right * x : move;
            _cc.Move((dir + Vector3.up * up) * (flySpeed * speedMultiplier * Time.deltaTime));
            return;
        }

        float speed = (kb.leftShiftKey.isPressed ? sprintSpeed : walkSpeed) * speedMultiplier;
        if (_cc.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
        if (_cc.isGrounded && kb.spaceKey.wasPressedThisFrame) _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        _verticalVelocity += gravity * Time.deltaTime;

        _cc.Move((move * speed + Vector3.up * _verticalVelocity) * Time.deltaTime);
    }

    private void OnGUI()
    {
        string status = _released
            ? $"Vitesse x{speedMultiplier:0.00}  (molette = régler, R = reset)"
            : "Chargement du terrain... (le déplacement sera possible dans un instant)";
        GUI.Label(new Rect(10, 10, 600, 24), status);
    }

    private void Look(Mouse mouse)
    {
        if (Cursor.lockState != CursorLockMode.Locked) return;
        Vector2 d = mouse.delta.ReadValue() * lookSensitivity;
        transform.Rotate(Vector3.up, d.x);
        _pitch = Mathf.Clamp(_pitch - d.y, -89f, 89f);
        if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
    }

    private void TryRelease()
    {
        if (voxelStreamer != null && voxelStreamer.isActiveAndEnabled)
        {
            Vector3 sp = transform.position;
            sp.y = voxelStreamer.SampleHeight(sp.x, sp.z) + spawnHeightAboveGround + 2f;
            transform.position = sp; // le streamer suit le joueur : il charge et cuit les colliders à la bonne hauteur
            if (!voxelStreamer.IsAreaReady(sp, readyRadiusChunks)) return;
        }
        else if (streamer != null)
        {
            // Une seule fois : on déplace le point de départ vers la terre ferme la plus proche (jamais dans l'eau).
            if (!_spawnResolved)
            {
                if (streamer.Model == null) return;
                if (streamer.TryFindDryLand(transform.position, minSpawnAboveSea, spawnSearchRadius, out Vector3 dry)) transform.position = dry;
                else Debug.LogWarning("[PrototypePlayer] Aucune terre ferme trouvée autour du départ.", this);
                _spawnResolved = true;
            }
            if (!streamer.IsAreaReady(transform.position, readyRadiusChunks)) return;
        }

        Vector3 p = transform.position;
        if (voxelStreamer != null && voxelStreamer.isActiveAndEnabled) p.y = voxelStreamer.SampleHeight(p.x, p.z) + spawnHeightAboveGround + 2f;
        else if (streamer != null) p.y = streamer.SampleHeight(p.x, p.z) + spawnHeightAboveGround;
        transform.position = p;
        _cc.enabled = true;
        _released = true;
    }
}
