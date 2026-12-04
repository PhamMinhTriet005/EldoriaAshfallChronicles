using UnityEngine;
using UnityEngine.InputSystem;

public class Aphylia : MonoBehaviour
{
    public Rigidbody2D myRigidbody;
    public float JumpStrength;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        if(Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            myRigidbody.linearVelocity = Vector2.up * JumpStrength;
        }
        if(Keyboard.current.aKey.isPressed)
        {
            myRigidbody.linearVelocityX -= 0.1f;
        }
        if (Keyboard.current.dKey.isPressed)
        {
            myRigidbody.linearVelocityX += 0.1f;
        }


    }
}
