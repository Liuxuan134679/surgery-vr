using Autohand;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ShuQi.VR
{
    [DefaultExecutionOrder(11000)]
    public sealed class FingertipUIPointer : HandCanvasPointer
    {
        public Finger finger;

        // TEST / RobotHand (R) / GrabPointer. Apply the same local pose to either hand.
        static readonly Quaternion GrabRotation = Quaternion.Euler(-9f, 0f, 0f);
        protected override Vector3 LineEnd(RaycastResult hit) => hit.worldPosition;

        void FollowHand()
        {
            if(!finger || !finger.hand) return;
            var hand = finger.hand.transform;
            transform.SetPositionAndRotation(hand.TransformPoint(0f, .04f, 0f), hand.rotation * GrabRotation);
        }

        protected override void Preprocess()
        {
            if(!isActiveAndEnabled) return;
            FollowHand();
            UICamera.farClipPlane=raycastLength;
            UICamera.transform.SetPositionAndRotation(transform.position,transform.rotation);
        }

        protected override void LateUpdate()
        {
            FollowHand();
            base.LateUpdate();
        }
    }
}
