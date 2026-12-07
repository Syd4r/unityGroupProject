using UnityEngine;

public class particlePlayer : MonoBehaviour
{
    public Rigidbody rb;
    public ParticleSystem particle;
    public FrogController frog;
    float lastSpeed;

    void FixedUpdate()
    {
        float speed = Vector3.Magnitude(rb.linearVelocity);
        //Debug.Log(rb.angularVelocity);
        if (!frog.isInWater)
        {
            if (lastSpeed - speed > 0.5f)
            {
                particle.transform.position = rb.transform.position;
                particle.transform.position -= new Vector3(0, .8f, 0);
                particle.transform.localScale = new Vector3(1, 1, 1) * Mathf.Clamp(speed / 5f, 0.5f, 2f);
                ParticleSystem.Burst burst = particle.emission.GetBurst(0);
                burst.count = (short)Mathf.Clamp(speed * 8, 1, 60);
                particle.emission.SetBurst(0, burst);
                particle.Play();
            }
        }
        lastSpeed = speed;
    }
}
