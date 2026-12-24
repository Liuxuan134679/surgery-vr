using Autohand;
using UnityEngine;

namespace ShuQi.VR
{
    public sealed class ScalpelAssembly : MonoBehaviour
    {
        public HallTool handle;
        public Grabbable blade;
        public PlacePoint socket;
        public Transform bladeHome;
        public bool Assembled => socket.placedObject==blade;
        public bool BladeHeld => blade.IsHeld() || blade.beingGrabbed;

        void Awake()
        {
            // Each gripping hand needs clearance from the other scalpel part until placement.
            var handleGrab=handle.GetComponent<Grabbable>();
            var handleCollider=handle.GetComponent<BoxCollider>();
            var bladeCollider=blade.GetComponent<BoxCollider>();
            if(bladeCollider && !handleGrab.heldIgnoreColliders.Contains(bladeCollider))
                handleGrab.heldIgnoreColliders.Add(bladeCollider);
            if(handleCollider && !blade.heldIgnoreColliders.Contains(handleCollider))
                blade.heldIgnoreColliders.Add(handleCollider);
            socket.OnPlaceEvent+=OnAssembled;
            blade.OnGrabEvent+=OnBladeGrabbed;
        }
        void OnDestroy()
        {
            if(socket) socket.OnPlaceEvent-=OnAssembled;
            if(blade) blade.OnGrabEvent-=OnBladeGrabbed;
        }
        void OnBladeGrabbed(Hand hand,Grabbable grabbed)
        {
            if(handle.hall) handle.hall.SetNotice("刀片已拿起：靠近刀柄前端会自动吸附，并松开拿刀片的手。");
        }
        void OnAssembled(PlacePoint point,Grabbable placed)
        {
            if(handle.hall) handle.hall.SetNotice("手术刀组装完成，刀片已锁定。握住刀柄即可整体拿取；放下后点击“复位器械”拆开重来。");
        }
        void Update()
        {
            socket.enabled=!HallRigUI.GameplayPaused && !Assembled;
            if(HallRigUI.GameplayPaused || Assembled || BladeHeld) return;
            var p=blade.transform.position;
            if(p.y<-.35f || Mathf.Abs(p.x)>3 || p.z< -2.8f || p.z>3)
            {
                ResetBlade();
                if(handle.hall) handle.hall.SetNotice("刀片已自动找回，可继续装配练习。");
            }
        }
        public bool ResetBlade()
        {
            if(BladeHeld) return false;
            socket.enabled=false;
            socket.Remove(blade); socket.StopHighlight(); blade.SetPlacePoint(null);
            blade.ActivateRigidbody(); blade.isGrabbable=true;
            blade.transform.SetPositionAndRotation(bladeHome.position,bladeHome.rotation);
            blade.body.position=bladeHome.position; blade.body.rotation=bladeHome.rotation;
            blade.body.velocity=blade.body.angularVelocity=Vector3.zero;
            return true;
        }
    }
}
