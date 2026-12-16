using Unity.Cinemachine;
using UnityEngine;

namespace Eldoria.Gameplay
{
    public class CameraTrackingTarget : MonoBehaviour
    {
        // Start is called once before the first execution of Update after the MonoBehaviour is created
        void Start()
        {
            CinemachineCamera camera = GetComponent<CinemachineCamera>();
            GameObject player = GameObject.FindGameObjectWithTag("Player"); 
            if (camera != null && player)
            {
                camera.Target.TrackingTarget = player.transform;
            }
        }

        // Update is called once per frame
        void Update()
        {
        
        }
    }
}
