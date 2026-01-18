using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[RequireComponent(typeof(CharacterController))]
public class FPSController : MonoBehaviour
{
    [Header("Movement Speeds")]
    public float walkSpeed = 5f;
    public float slowWalkSpeed = 2.5f;
    public float sprintSpeed = 8f;
    public float crouchSpeed = 2f;
    public float exhaustedSpeed = 3f;

    [Header("Jump & Gravity")]
    public float gravity = -9.81f;
    public float jumpHeight = 1.5f;

    [Header("Mouse Look")]
    public float mouseSensitivity = 2f;
    public Transform cameraPivot;

    [Header("Crouch")]
    public float standingHeight = 1.8f;
    public float crouchingHeight = 1.0f;
    public float crouchCameraOffset = -0.4f;
    public float crouchSmoothness = 12f;
    public LayerMask ceilingMask;

    [Header("Sprint Stamina")]
    public float maxStamina = 5f;
    public float staminaDrainRate = 1f;
    public float staminaRegenRate = 1.25f;
    public float exhaustionCooldown = 2f;

    [Header("FOV")]
    public float normalFOV = 60f;
    public float sprintFOV = 78f;
    public float fovSmoothness = 10f;

    [Header("Head Bob (Visual Only)")]
    public float bobFrequency = 1.8f;
    public float bobAmplitude = 0.05f;
    public float bobReturnSmoothness = 10f;

    [Header("UI")]
    public Image staminaBar;

    // ---------------- PRIVATE ----------------

    CharacterController controller;
    PlayerInputActions input;
    Camera cam;

    Vector2 moveInput;
    Vector2 lookInput;

    float yVelocity;
    float xRotation;
    float currentHeight;
    float bobTimer;

    bool isSprinting;
    bool isSlowWalking;
    bool isCrouching;
    bool crouchHeld;
    bool isExhausted;

    float stamina;
    float exhaustionTimer;

    Vector3 cameraStandingLocalPos;
    Vector3 cameraCrouchBasePos;
    Vector3 headBobOffset;

    // ---------------- UNITY ----------------

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        input = new PlayerInputActions();
        cam = cameraPivot.GetComponentInChildren<Camera>();

        stamina = maxStamina;
        currentHeight = standingHeight;

        cameraStandingLocalPos = cameraPivot.localPosition;
        cameraCrouchBasePos = cameraStandingLocalPos;

        input.Player.Move.performed += ctx => moveInput = ctx.ReadValue<Vector2>();
        input.Player.Move.canceled += _ => moveInput = Vector2.zero;

        input.Player.Look.performed += ctx => lookInput = ctx.ReadValue<Vector2>();
        input.Player.Look.canceled += _ => lookInput = Vector2.zero;

        input.Player.Sprint.performed += _ => isSprinting = true;
        input.Player.Sprint.canceled += _ => isSprinting = false;

        input.Player.SlowWalk.performed += _ => isSlowWalking = true;
        input.Player.SlowWalk.canceled += _ => isSlowWalking = false;

        input.Player.Crouch.performed += _ =>
        {
            crouchHeld = true;
            isCrouching = true;
        };

        input.Player.Crouch.canceled += _ =>
        {
            crouchHeld = false;
        };

        input.Player.Jump.performed += _ => TryJump();
    }

    void OnEnable()
    {
        input.Enable();
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        cam.fieldOfView = normalFOV;
    }

    void OnDisable()
    {
        input.Disable();
    }

    void Update()
    {
        HandleMovement();
        HandleLook();
        HandleCrouch();
        HandleStamina();
        HandleFOV();
        HandleHeadBob();
        ApplyCameraPosition();
        UpdateUI();
    }

    // ---------------- MOVEMENT ----------------

    void HandleMovement()
    {
        float speed = GetSpeed();
        Vector3 move = transform.right * moveInput.x + transform.forward * moveInput.y;
        Vector3 horizontal = move * speed;

        if (controller.isGrounded && yVelocity < 0)
            yVelocity = -2f;

        yVelocity += gravity * Time.deltaTime;
        controller.Move((horizontal + Vector3.up * yVelocity) * Time.deltaTime);
    }

    float GetSpeed()
    {
        if (isExhausted) return exhaustedSpeed;
        if (isCrouching) return crouchSpeed;
        if (isSlowWalking) return slowWalkSpeed;
        if (isSprinting && stamina > 0f) return sprintSpeed;
        return walkSpeed;
    }

    void TryJump()
    {
        if (!controller.isGrounded || isCrouching)
            return;

        yVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
    }

    // ---------------- CROUCH + CEILING ----------------

    void HandleCrouch()
    {
        if (!crouchHeld && isCrouching && !IsCeilingBlocked())
            isCrouching = false;

        float targetHeight = isCrouching ? crouchingHeight : standingHeight;

        currentHeight = Mathf.Lerp(
            currentHeight,
            targetHeight,
            crouchSmoothness * Time.deltaTime
        );

        controller.height = currentHeight;
        controller.center = new Vector3(0, currentHeight / 2f, 0);

        Vector3 targetBase =
            cameraStandingLocalPos +
            Vector3.up * (isCrouching ? crouchCameraOffset : 0f);

        cameraCrouchBasePos = Vector3.Lerp(
            cameraCrouchBasePos,
            targetBase,
            crouchSmoothness * Time.deltaTime
        );
    }

    bool IsCeilingBlocked()
    {
        float castDistance = standingHeight - crouchingHeight;
        Vector3 origin = transform.position + Vector3.up * crouchingHeight;

        return Physics.SphereCast(
            origin,
            controller.radius * 0.9f,
            Vector3.up,
            out _,
            castDistance,
            ceilingMask
        );
    }

    // ---------------- STAMINA ----------------

    void HandleStamina()
    {
        if (isSprinting && !isCrouching && moveInput.y > 0 && !isExhausted)
        {
            stamina -= staminaDrainRate * Time.deltaTime;

            if (stamina <= 0)
            {
                stamina = 0;
                isExhausted = true;
                exhaustionTimer = exhaustionCooldown;
            }
        }
        else
        {
            if (isExhausted)
            {
                exhaustionTimer -= Time.deltaTime;
                if (exhaustionTimer <= 0)
                    isExhausted = false;
            }
            else
            {
                stamina = Mathf.Min(
                    maxStamina,
                    stamina + staminaRegenRate * Time.deltaTime
                );
            }
        }
    }

    // ---------------- LOOK ----------------

    void HandleLook()
    {
        float mouseX = lookInput.x * mouseSensitivity;
        float mouseY = lookInput.y * mouseSensitivity;

        xRotation -= mouseY;
        xRotation = Mathf.Clamp(xRotation, -80f, 80f);

        cameraPivot.localRotation = Quaternion.Euler(xRotation, 0f, 0f);
        transform.Rotate(Vector3.up * mouseX);
    }

    // ---------------- FOV ----------------

    void HandleFOV()
    {
        float target =
            (isSprinting && !isCrouching && !isExhausted)
            ? sprintFOV
            : normalFOV;

        cam.fieldOfView = Mathf.Lerp(
            cam.fieldOfView,
            target,
            fovSmoothness * Time.deltaTime
        );
    }

    // ---------------- HEAD BOB (VISUAL ONLY) ----------------

    void HandleHeadBob()
    {
        if (!controller.isGrounded || moveInput.sqrMagnitude < 0.01f)
        {
            bobTimer = 0f;
            headBobOffset = Vector3.Lerp(
                headBobOffset,
                Vector3.zero,
                bobReturnSmoothness * Time.deltaTime
            );
            return;
        }

        float speedRatio = GetSpeed() / sprintSpeed;
        float frequency = bobFrequency * speedRatio;
        float amplitude = bobAmplitude * speedRatio;

        if (isCrouching)
            amplitude *= 0.5f;

        bobTimer += Time.deltaTime * frequency;
        float yOffset = Mathf.Sin(bobTimer * Mathf.PI * 2f) * amplitude;

        headBobOffset = new Vector3(0f, yOffset, 0f);
    }

    // ---------------- CAMERA COMPOSITION ----------------

    void ApplyCameraPosition()
    {
        cameraPivot.localPosition = cameraCrouchBasePos + headBobOffset;
    }

    // ---------------- UI ----------------

    void UpdateUI()
    {
        if (staminaBar)
            staminaBar.fillAmount = stamina / maxStamina;
    }
}
