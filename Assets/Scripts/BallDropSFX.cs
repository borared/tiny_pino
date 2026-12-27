using UnityEngine;

/// <summary>
/// Plays a sound effect when a dropped ball touches the ground.
/// Armed by PlayerPickup when Pino drops or throws a ball.
/// </summary>
public class BallDropSFX : MonoBehaviour
{
    public AudioClip dropSFX;
    [Range(0f, 1f)] public float sfxVolume = 1f;
    [Tooltip("Minimum upward normal Y to count as touching the ground.")]
    [SerializeField, Range(0f, 1f)] private float minGroundNormalY = 0.3f;

    private AudioSource audioSource;
    private bool armed;

    public void Arm(AudioClip fallbackClip = null, float fallbackVolume = 1f)
    {
        if (dropSFX == null && fallbackClip != null)
        {
            dropSFX = fallbackClip;
            sfxVolume = fallbackVolume;
        }
        armed = true;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!armed || dropSFX == null)
            return;

        bool hitGround = false;
        for (int i = 0; i < collision.contactCount; i++)
        {
            if (collision.GetContact(i).normal.y >= minGroundNormalY)
            {
                hitGround = true;
                break;
            }
        }

        if (!hitGround)
            return;

        armed = false;

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
                audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        audioSource.PlayOneShot(dropSFX, sfxVolume);
    }
}
