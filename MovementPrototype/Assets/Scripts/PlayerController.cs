using UnityEngine;

public class PlayerController : MonoBehaviour
{
    [SerializeField] private float move_speed;
    [SerializeField] private float jump_speed;
    [SerializeField] private float horizontal_drag;
    
    private Rigidbody2D rb;
    
    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
    }

    void Update()
    {
        if (Input.GetKey(KeyCode.W))
    }
}
