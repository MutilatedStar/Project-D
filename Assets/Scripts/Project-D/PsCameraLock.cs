using Ilumisoft.HealthSystem;
using UnityEngine;

/// <summary>
/// LOCKS THE CAMERA TO THE PLAYER. Put it on the camera object (the one with the Camera and PixelPerfectCamera, named "Player 1" in the Puzzle scene).
///
/// Every frame, after everything else has moved (it runs last), the camera is put exactly on the player: no smoothing, no lag, no catching up.
/// So when the player is moved to another room (Level Select, StageLauncher, a door, a respawn) the camera is already there.
/// It keeps the camera's own Z, so a 2D camera stays at -10.
///
///   Player Number   1 to 4: which player the camera is locked to (CoopHealth number).
///   Offset          shifts the camera from the player's position (x right, y up), for example to frame the body instead of the feet.
///   Smooth Time     0 = locked exactly. A small value (0.1) gives a gentle follow instead.
///
/// For two-player split screen turn this component OFF: the SplitScreenCamera already splits and follows there.
/// </summary>
[DefaultExecutionOrder(32000)]
public class PsCameraLock : MonoBehaviour
{
    [SerializeField, Range(1, 4)] private int playerNumber = 1;
    [SerializeField] private Vector2 offset = Vector2.zero;
    [SerializeField, Min(0f)] private float smoothTime = 0f;
    [SerializeField] private bool keepCameraZ = true;

    private Transform target;
    private Vector2 velocity;

    private void OnEnable()
    {
        target = null;
        velocity = Vector2.zero;
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            CoopHealth p = CoopHealth.Get(playerNumber);
            if (p != null) target = p.transform;
        }
        if (target == null) return;   // no player yet: stay where the camera is

        Vector3 here = transform.position;
        Vector2 want = new Vector2(target.position.x + offset.x, target.position.y + offset.y);

        Vector2 next;
        if (smoothTime <= 0.0001f)
        {
            next = want;
        }
        else
        {
            next = Vector2.SmoothDamp(new Vector2(here.x, here.y), want, ref velocity, smoothTime);
        }

        transform.position = new Vector3(next.x, next.y, keepCameraZ ? here.z : target.position.z);
    }
}
