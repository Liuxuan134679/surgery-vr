#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Autohand;
using ShuQi.VR;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

[DefaultExecutionOrder(12000)]
public sealed partial class HallRuntimeCheck : MonoBehaviour
{
    static readonly string Work=Path.GetFullPath("Temp/LearningHallChecks");
    const string Marker="Temp/HallRuntimeCheck.active";
    XRSimulatedController leftDevice,rightDevice;
    XRSimulatedHMD headDevice;
    XRSimulatedControllerState left,right;
    XRSimulatedHMDState head;
    HallRigUI rig;
    LearningHallController hall;
    readonly List<string> passed=new List<string>(), errors=new List<string>();
    HallProgress oldProgress;
    InputSettings oldInputSettings;
    List<TrainingRecord> oldRecords;
    string stage="initialization";
    bool finished;
    float startedTime;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin()
    {
        if(File.Exists(Marker) && !FindObjectOfType<HallRuntimeCheck>()) new GameObject("Temporary hall runtime verification").AddComponent<HallRuntimeCheck>();
    }
    void Awake() { startedTime=Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject); Directory.CreateDirectory(Work); File.WriteAllText(Work+"/runtime-progress.txt",""); File.WriteAllText(Work+"/runtime-errors.txt",""); File.WriteAllText(Work+"/runtime-result.txt","RUNNING"); Application.logMessageReceived+=OnLog; }
    void Update()
    {
        if(!finished && Time.realtimeSinceStartup-startedTime>740)
        {
            File.WriteAllText(Work+"/runtime-result.txt","FAIL timeout at "+stage);
            if(File.Exists(Marker)) File.Delete(Marker);
            finished=true; EditorApplication.isPlaying=false;
        }
    }
    void OnLog(string message,string stack,LogType type)
    {
        if(type!=LogType.Error && type!=LogType.Exception && type!=LogType.Assert) return;
        errors.Add(stage+": "+message); File.WriteAllLines(Work+"/runtime-errors.txt",errors);
        if(type==LogType.Exception && !finished)
        {
            finished=true;
            if(File.Exists(Marker)) File.Delete(Marker);
            File.WriteAllText(Work+"/runtime-result.txt","FAIL "+stage+"\n"+message);
            EditorApplication.delayCall+=()=>EditorApplication.isPlaying=false;
        }
    }
    void Check(bool value,string message)
    {
        if(value) return;
        File.WriteAllText(Work+"/runtime-result.txt","FAIL "+stage+"\n"+message);
        if(File.Exists(Marker)) File.Delete(Marker);
        finished=true;
        EditorApplication.delayCall+=()=>EditorApplication.isPlaying=false;
        throw new Exception(message);
    }
    void Pass(string name) { passed.Add(name); File.WriteAllLines(Work+"/runtime-progress.txt",passed); }
    void Capture(string name,bool showHands=false,Transform focus=null,Transform station=null,Transform lookAt=null)
    {
        Canvas.ForceUpdateCanvases();
        var camera=new GameObject("Temporary UI verification camera").AddComponent<Camera>();
        camera.transform.SetPositionAndRotation(new Vector3(0,1.65f,-.65f),Quaternion.identity);
        if(showHands) camera.transform.SetPositionAndRotation(rig.player.headCamera.transform.position,rig.player.headCamera.transform.rotation);
        camera.fieldOfView=78; camera.nearClipPlane=.04f; camera.farClipPlane=20;
        if(lookAt) camera.transform.LookAt(lookAt);
        if(focus) { camera.transform.SetPositionAndRotation(focus.TransformPoint(new Vector3(0,.3f,0)),focus.rotation*Quaternion.Euler(90,0,0)); camera.orthographic=true; camera.orthographicSize=.12f; camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.10f,.23f,.27f); camera.farClipPlane=.38f; }
        if(station)
        {
            bool tray=station==hall.drills.cottonStation;
            Vector3 center=station.position+(tray?new Vector3(.145f,.036f,0):new Vector3(.045f,.12f,0));
            Vector3 eye=center+(tray?new Vector3(-.04f,.28f,-.17f):new Vector3(-.12f,.095f,-.26f));
            camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(center-eye));
            camera.fieldOfView=55;
        }
        var target=new RenderTexture(1440,1000,24); var texture=new Texture2D(1440,1000,TextureFormat.RGB24,false); var previous=RenderTexture.active;
        var handRenderers=rig.player.handLeft.GetComponentsInChildren<Renderer>().Concat(rig.player.handRight.GetComponentsInChildren<Renderer>()).Where(r=>r.enabled).ToArray();
        try {
            if(!showHands) foreach(var renderer in handRenderers) renderer.enabled=false;
            camera.targetTexture=target; camera.Render(); RenderTexture.active=target;
            texture.ReadPixels(new Rect(0,0,1440,1000),0,0); texture.Apply(); File.WriteAllBytes(Work+"/ui-"+name+".png",texture.EncodeToPNG());
        }
        finally { foreach(var renderer in handRenderers) if(renderer) renderer.enabled=true; RenderTexture.active=previous; camera.targetTexture=null; target.Release(); Destroy(target); Destroy(texture); Destroy(camera.gameObject); }
    }
    Button Button(string name)=>hall.uiRoot.GetComponentsInChildren<Button>(true).Single(b=>b.name==name);
    void Queue() { InputSystem.QueueStateEvent(headDevice,head); InputSystem.QueueStateEvent(leftDevice,left); InputSystem.QueueStateEvent(rightDevice,right); }
    void Grip(bool isLeft,bool pressed)
    {
        if(isLeft) { left.grip=pressed?1:0; left=left.WithButton(ControllerButton.GripButton,pressed); }
        else { right.grip=pressed?1:0; right=right.WithButton(ControllerButton.GripButton,pressed); }
        Queue();
    }
    void Trigger(bool pressed,bool isLeft=false)
        => Trigger(pressed?1f:0f,isLeft);
    void Trigger(float pressure,bool isLeft)
    {
        if(isLeft) { left.trigger=pressure; left=left.WithButton(ControllerButton.TriggerButton,pressure>=.5f); }
        else { right.trigger=pressure; right=right.WithButton(ControllerButton.TriggerButton,pressure>=.5f); }
        Queue();
    }
    void Pose(bool isLeft,Vector3 world,Quaternion rotation)
    {
        var controller=isLeft?rig.leftController:rig.rightController;
        Vector3 p=controller.parent.InverseTransformPoint(world); Quaternion r=Quaternion.Inverse(controller.parent.rotation)*rotation;
        if(isLeft) { left.devicePosition=p; left.deviceRotation=r; } else { right.devicePosition=p; right.deviceRotation=r; }
        Queue();
    }
    // Check the tracked camera and the physical player after input resumes, not QuestRig's root.
    void CheckStation(Transform stand,Transform panel)
    {
        var player=rig.player;
        var eye=player.headCamera.transform;
        var offset=Vector3.ProjectOnPlane(eye.position-stand.position,Vector3.up);
        var heading=Vector3.ProjectOnPlane(eye.forward,Vector3.up);
        float yaw=Vector3.Angle(heading,stand.forward);
        var local=Quaternion.Inverse(stand.rotation)*(panel.position-stand.position);
        Check(player.useMovement && offset.magnitude<.06f && Vector3.Distance(player.body.position,stand.position)<.06f && yaw<1f,
            stand.name+" after fade: eye "+eye.position+" body "+player.body.position+" heading error "+yaw);
        Check(local.z>.75f && local.z<2.4f && Mathf.Abs(local.x)<local.z*.45f &&
            Mathf.Abs(panel.position.y-eye.position.y)<.55f && Vector3.Dot(panel.forward,stand.forward)>.9f,
            stand.name+" panel outside forward view: "+local);
        File.AppendAllText(Work+"/stations.txt",stand.name+" eye="+eye.position.ToString("F3")+" yawError="+yaw.ToString("F2")+" panel="+local.ToString("F3")+"\n");
    }

    void CheckCart(ProcedureIntake ui)
    {
        var cart=ui.preop.instrumentCartRoot;
        CheckStation(cart.Find("PreparationInteraction/Spawn_InitialCount"),ui.panel.transform);
        Check(!cart.Find("CountBoard_StaticUI").gameObject.activeInHierarchy,"Static cart sign obscures actions");
    }

    void CheckReach(params Transform[] targets)
    {
        var eye=rig.player.headCamera.transform;
        foreach(var target in targets)
        {
            var d=Vector3.ProjectOnPlane(target.position-eye.position,Vector3.up);
            Check(d.magnitude<.72f && Vector3.Dot(eye.forward,d)>0f,target.name+" outside standing reach "+d);
        }
    }

    IEnumerator CheckHallStations()
    {
        stage="Hall entry, pitched turn, training reach and return";
        CheckStation(hall.spawn,hall.uiRoot);
        head.centerEyeRotation=head.deviceRotation=Quaternion.Euler(32f,51f,8f);
        Queue();
        yield return new WaitForSeconds(.15f);
        hall.Reposition(hall.trainingStand);
        yield return new WaitForSeconds(.35f);
        CheckStation(hall.trainingStand,hall.uiRoot);
        CheckReach(hall.tools.Select(item=>item.home).ToArray());
        head.centerEyeRotation=head.deviceRotation=Quaternion.identity;
        Queue();
        yield return new WaitForSeconds(.15f);
        hall.Reposition(hall.spawn);
        yield return new WaitForSeconds(.35f);
        CheckStation(hall.spawn,hall.uiRoot);
        Pass(stage);
    }

    IEnumerator FindRig()
    {
        foreach(var simulator in FindObjectsOfType<XRDeviceSimulator>()) simulator.gameObject.SetActive(false);
        rig=FindObjectOfType<HallRigUI>(); hall=FindObjectOfType<LearningHallController>();
        Check(rig,"Rig UI missing");
        if(Application.isBatchMode)
        {
            // Animated approach also waits for end-of-frame. Keep real grip and release inputs.
            rig.player.handLeft.grabType=rig.player.handRight.grabType=GrabType.InstantGrab;
        }
        float offset=rig.player.trackingContainer.localPosition.y;
        head=new XRSimulatedHMDState(); head.Reset(); head.isTracked=true; head.trackingState=3;
        head.centerEyePosition=head.devicePosition=new Vector3(0,1.65f-offset,0);
        left=new XRSimulatedControllerState {isTracked=true,trackingState=3,devicePosition=new Vector3(-.3f,1.15f-offset,.35f),deviceRotation=Quaternion.identity};
        right=new XRSimulatedControllerState {isTracked=true,trackingState=3,devicePosition=new Vector3(.3f,1.15f-offset,.35f),deviceRotation=Quaternion.identity};
        Queue(); yield return new WaitForSeconds(.6f);
        Check(FindObjectsOfType<EventSystem>().Length==1,"Duplicate EventSystem after load");
    }
    IEnumerator Aim(Button target,bool isLeft=false)
    {
        Check(target.isActiveAndEnabled && target.interactable,"Button not available for pointing: "+target.name);
        yield return AimAt(target.transform.position,isLeft);
        if(!rig.pointer.currTarget || (rig.pointer.currTarget!=target.gameObject && !rig.pointer.currTarget.transform.IsChildOf(target.transform)))
        {
            var hits=Physics.RaycastAll(rig.pointer.transform.position,rig.pointer.transform.forward,4f);
            string blockers=string.Join(", ",hits.Select(h=>h.collider.name+"@L"+h.collider.gameObject.layer+"("+h.distance.ToString("F2")+"m)"));
            float ang=Vector3.Angle(rig.pointer.transform.forward,target.transform.position-rig.pointer.transform.position);
            Check(false,"UI ray did not hit "+target.name+" (hit "+(rig.pointer.currTarget?rig.pointer.currTarget.name:"nothing")+") ptrEnabled="+rig.pointer.enabled+" held="+(rig.player.handRight.holdingObj?rig.player.handRight.holdingObj.name:"none")+" grabbing="+rig.player.handRight.IsGrabbing()+" ang="+ang.ToString("F1")+" pos="+rig.pointer.transform.position+" blockers=["+blockers+"]");
        }
    }
    IEnumerator AimAt(Vector3 point,bool isLeft=false)
    {
        var eye=rig.player.headCamera.transform;
        var rotation=hall?Quaternion.identity:eye.rotation;
        Vector3 position=eye.position+rotation*new Vector3(isLeft?-.2f:.2f,-.25f,.4f);
        var controller=isLeft?rig.leftController:rig.rightController;
        Pose(isLeft,position,rotation); yield return new WaitForSeconds(.2f);
        // At a steep angle the simulated physics hand can still be following its controller after five updates.
        for(int i=0;i<8;i++)
        {
            if(i>=5 && Vector3.Angle(rig.pointer.transform.forward,point-rig.pointer.transform.position)<.35f) break;
            var correction=Quaternion.FromToRotation(rig.pointer.transform.forward,point-rig.pointer.transform.position);
            Pose(isLeft,position,correction*controller.rotation); yield return new WaitForSeconds(.15f);
        }
    }
    IEnumerator CheckPanelRay()
    {
        var bg=hall.uiRoot.Find("Background");
        var line=rig.pointer.GetComponent<LineRenderer>();
        foreach(var point in new[]{new Vector3(0,315,0),new Vector3(-1040,0,0),new Vector3(1030,-480,0)})
        {
            yield return AimAt(bg.TransformPoint(point));
            Check(rig.pointer.currTarget==bg.gameObject && line.enabled,"Panel title or empty space hid the ray: "+point);
            yield return CheckGrabPointerPose(false);
        }
        var mode=hall.Mode;
        Capture("panel-blank-hover",true);
        for(int i=0;i<8;i++)
        {
            Pose(false,rig.rightController.position+Vector3.left*.009f,rig.rightController.rotation);
            yield return null;
            yield return CheckGrabPointerPose(false);
        }
        Trigger(true); yield return new WaitForSeconds(.2f);
        Check(!FindObjectOfType<AutoInputModule>().GetData(0).pointerPress,"Blank panel space captured a click");
        Trigger(false); yield return new WaitForSeconds(.2f);
        Check(hall.homePage.activeSelf && hall.Mode==mode,"Blank panel click changed the page or mode");
        yield return AimAt(bg.TransformPoint(new Vector3(1260,0,0)));
        Check(!line.enabled && !rig.pointer.hitPointMarker.activeSelf,"Ray remained visible off the panel");
    }
    Action afterPointer;
    void LateUpdate()
    {
        var check=afterPointer;
        afterPointer=null;
        check?.Invoke();
    }
    IEnumerator CheckGrabPointerPose(bool isLeft)
    {
        // The beam is written in LateUpdate at order 11000. Batch mode has no WaitForEndOfFrame.
        afterPointer=()=>VerifyBeam(isLeft);
        yield return null;
    }
    void VerifyBeam(bool isLeft)
    {
        var hand=(isLeft?rig.player.handLeft:rig.player.handRight).transform;
        var line=rig.pointer.GetComponent<LineRenderer>();
        // Serialized TEST GrabPointer rotation. The original Euler hint is zero.
        var reference=new Quaternion(-.078459024f,0,0,.99691737f);
        var localOrigin=hand.InverseTransformPoint(line.GetPosition(0));
        float angle=Quaternion.Angle(Quaternion.Inverse(hand.rotation)*rig.pointer.transform.rotation,reference);
        Check(Vector3.Distance(localOrigin,new Vector3(0,.04f,0))<.0001f && angle<.1f,"UI ray differs from TEST GrabPointer: "+localOrigin+" angle error "+angle);
        var hit=FindObjectOfType<AutoInputModule>().GetData(0).pointerCurrentRaycast;
        Check(line.enabled && Vector3.Distance(line.GetPosition(0),rig.pointer.transform.position)<.0001f,"Visible ray detached from GrabPointer");
        Check(hit.gameObject && Vector3.Distance(line.GetPosition(line.positionCount-1),hit.worldPosition)<.0001f,"Visible ray misses the UI hit point");
        Check(Vector3.Distance(line.GetPosition(line.positionCount-1),rig.pointer.hitPointMarker.transform.position)<.001f,"Visible ray stops before the UI cursor");
        File.AppendAllText(Work+"/grab-pointer-result.txt",(isLeft?"Left":"Right")+" "+hit.gameObject.name+" local origin="+localOrigin.ToString("F5")+" angle error="+angle+" deg, hit error="+Vector3.Distance(line.GetPosition(line.positionCount-1),hit.worldPosition)+"m\n");
    }
    IEnumerator Click(Button target,bool isLeft=false)
    {
        yield return Aim(target,isLeft); yield return CheckGrabPointerPose(isLeft); int clicks=0; UnityEngine.Events.UnityAction count=()=>clicks++; target.onClick.AddListener(count);
        var finger=rig.pointer.finger;
        Vector3 relaxedTip=finger.hand.transform.InverseTransformPoint(finger.tip.position);
        Trigger(true,isLeft); yield return new WaitForSeconds(.25f); yield return CheckGrabPointerPose(isLeft);
        float curl=Vector3.Distance(relaxedTip,finger.hand.transform.InverseTransformPoint(finger.tip.position));
        Check(curl>.005f,"UI pointer prevented the natural trigger-driven finger gesture");
        File.AppendAllText(Work+"/grab-pointer-result.txt",(isLeft?"Left":"Right")+" natural finger curl="+curl+"m\n");
        if(target.name=="ModeIndependent") Capture(isLeft?"natural-hand-left-pressed":"natural-hand-right-pressed",true);
        Check(FindObjectOfType<AutoInputModule>().GetData(0).pointerPress==target.gameObject,"Missing press on "+target.name);
        Trigger(false,isLeft); yield return new WaitForSeconds(.18f);
        target.onClick.RemoveListener(count);
        Check(clicks==1,"A UI click did not execute exactly once");
    }
    IEnumerator GrabTool(HallTool tool,bool isLeft,bool moveTool=true)
        => GrabObject(tool.GetComponent<Grabbable>(),isLeft,moveTool);
    IEnumerator GrabObject(Grabbable tool,bool isLeft,bool moveTool=true)
    {
        var hand=isLeft?rig.player.handLeft:rig.player.handRight;
        if(moveTool)
        {
            tool.GetComponent<Rigidbody>().useGravity=false;
            tool.transform.SetPositionAndRotation(hand.palmTransform.position+hand.palmTransform.forward*.08f,Quaternion.LookRotation(hand.palmTransform.right,hand.palmTransform.up));
            tool.GetComponent<Rigidbody>().position=tool.transform.position; tool.GetComponent<Rigidbody>().rotation=tool.transform.rotation; tool.GetComponent<Rigidbody>().velocity=tool.GetComponent<Rigidbody>().angularVelocity=Vector3.zero;
            Physics.SyncTransforms(); yield return new WaitForFixedUpdate();
        }
        else
        {
            var follow=isLeft?rig.leftController:rig.rightController;
            Vector3 offset=follow.position-hand.palmTransform.position;
            Pose(isLeft,tool.transform.position-hand.palmTransform.forward*.04f+offset,follow.rotation);
            yield return new WaitForSeconds(.5f);
        }
        // The fixture teleports a tool; invalidate AutoHand's cached highlight before sending a real grip input.
        hand.highlighter.ClearHighlights(); hand.highlighter.UpdateHighlight(true,true);
        Grip(isLeft,true);
        float until=Time.realtimeSinceStartup+3;
        while((hand.holdingObj!=tool || !tool.GetHeldBy().Contains(hand)) && Time.realtimeSinceStartup<until) yield return null;
        File.WriteAllText(Work+"/grab-state.txt",stage+" hand="+hand.palmTransform.position+" tool="+tool.transform.position+" held="+(hand.holdingObj?hand.holdingObj.name:"none"));
        Check(hand.holdingObj==tool && tool.GetHeldBy().Contains(hand),"Controller grip did not grab "+tool.name);
    }
    float TipWidth(HallTool tool)
    {
        var mesh=new Mesh();
        tool.jaws.BakeMesh(mesh);
        var vertices=mesh.vertices; Destroy(mesh);
        float edge=vertices.Min(v=>v.x)+.003f;
        var tips=vertices.Where(v=>v.x<edge);
        return tips.Max(v=>v.z)-tips.Min(v=>v.z);
    }
    IEnumerator CheckJaws(HallTool tool,bool isLeft)
    {
        float rest=TipWidth(tool);
        hall.SetHandedness(isLeft); yield return new WaitForSeconds(.2f);
        yield return GrabTool(tool,isLeft); yield return new WaitForSeconds(.35f);
        float open=TipWidth(tool);
        Check(open>.014f && !rig.pointer.enabled,tool.name+" did not open or blocked the wrong UI hand");
        Capture(tool.name+"-open",false,tool.transform);
        Trigger(.5f,isLeft); yield return new WaitForSeconds(.25f);
        float half=TipWidth(tool);
        Trigger(true,isLeft); yield return new WaitForSeconds(.25f);
        float closed=TipWidth(tool);
        Capture(tool.name+"-closed",false,tool.transform);
        File.AppendAllText(Work+"/jaws-result.txt",tool.name+" rest/open/half/closed (mm): "+string.Join(", ",new[]{rest,open,half,closed}.Select(w=>(w*1000).ToString("F2")))+"\n");
        Check(closed<.006f && open-half>.004f && half-closed>.004f,tool.name+" did not close progressively");
        Trigger(false,isLeft); yield return new WaitForSeconds(.22f);
        Check(Mathf.Abs(TipWidth(tool)-open)<.0005f,tool.name+" stayed closed after trigger release");
        Trigger(true,isLeft); yield return new WaitForSeconds(.2f);
        Grip(isLeft,false); yield return new WaitForSeconds(.3f);
        Check(!tool.Grab.IsHeld() && Mathf.Abs(TipWidth(tool)-rest)<.0005f,tool.name+" did not return to its resting pose");
        Trigger(false,isLeft); yield return new WaitForSeconds(.2f);
        tool.GetComponent<Rigidbody>().useGravity=true; tool.ResetTool();
    }
    IEnumerator CheckScalpelAssembly()
    {
        var assembly=hall.tools[0].GetComponent<ScalpelAssembly>();
        Check(assembly && !assembly.Assembled,"Scalpel must start disassembled");
        Check(!assembly.socket.CanPlace(hall.tools[1].Grab),"Forceps was accepted as a blade");
        Capture("scalpel-separated",false,assembly.handle.transform);
        for(int cycle=0;cycle<2;cycle++)
        {
            bool handleLeft=cycle==0, bladeLeft=!handleLeft;
            Pose(true,rig.player.headCamera.transform.position+new Vector3(-.3f,-.25f,.35f),Quaternion.identity);
            Pose(false,rig.player.headCamera.transform.position+new Vector3(.3f,-.25f,.35f),Quaternion.identity);
            yield return new WaitForSeconds(.3f);
            yield return GrabTool(assembly.handle,handleLeft); yield return GrabObject(assembly.blade,bladeLeft);
            // AutoHand returns the physical hand to its controller after the grab event.
            yield return new WaitForSeconds(.5f);
            Check(!assembly.Assembled,"Separated held parts snapped from too far away");
            hall.ResetTools(); Check(assembly.BladeHeld && assembly.handle.Grab.IsHeld(),"Reset stole a held scalpel part");
            float bench=HallRecords.Progress.benchOffset; hall.AdjustBench(-.025f);
            Check(HallRecords.Progress.benchOffset==bench,"Bench moved while a scalpel part was held");
            assembly.blade.body.useGravity=true;
            var controller=bladeLeft?rig.leftController:rig.rightController;
            Quaternion rotation=assembly.socket.placedOffset.rotation*Quaternion.Inverse(assembly.blade.transform.rotation);
            Pose(bladeLeft,assembly.socket.placedOffset.position-rotation*(assembly.blade.transform.position-controller.position),rotation*controller.rotation);
            float until=Time.realtimeSinceStartup+3;
            while(!assembly.Assembled && Time.realtimeSinceStartup<until) yield return null;
            yield return new WaitForSeconds(.2f);
            if(!assembly.Assembled) Capture("scalpel-snap-failed",true);
            Check(assembly.Assembled,"Approaching the socket did not assemble the scalpel");
            Check((bladeLeft?left.grip:right.grip)>0 && !assembly.BladeHeld,"Snap did not automatically release the blade hand");
            Check(!assembly.blade.isGrabbable && !assembly.blade.body && assembly.blade.transform.IsChildOf(assembly.handle.transform),"Assembled blade is not locked to the handle");
            Grip(bladeLeft,false);
            var handleController=handleLeft?rig.leftController:rig.rightController;
            Pose(handleLeft,handleController.position+new Vector3(.1f,.08f,0),Quaternion.Euler(0,25,0)*handleController.rotation);
            yield return new WaitForSeconds(.35f);
            Check(Vector3.Distance(assembly.blade.transform.position,assembly.socket.placedOffset.position)<.001f && Quaternion.Angle(assembly.blade.transform.rotation,assembly.socket.placedOffset.rotation)<.1f,"Blade did not follow the held assembled scalpel");
            if(cycle==0) Capture("scalpel-assembled",false,assembly.handle.transform);
            hall.ResetTools(); Check(assembly.Assembled,"Reset dismantled the held scalpel");
            Grip(handleLeft,false); yield return new WaitForSeconds(.2f);
            yield return GrabTool(assembly.handle,bladeLeft); yield return new WaitForSeconds(.3f);
            Check(assembly.Assembled && !assembly.blade.body,"Picking up the assembled scalpel detached its blade");
            Grip(bladeLeft,false); yield return new WaitForSeconds(.2f);
            hall.ResetTools();
            Check(Vector3.Distance(assembly.blade.transform.position,assembly.bladeHome.position)<.001f,"Reset did not restore the blade spawn pose");
            yield return new WaitForSeconds(.1f);
            Check(!assembly.Assembled && assembly.blade.isGrabbable && assembly.blade.body && !assembly.blade.transform.IsChildOf(assembly.handle.transform),"Reset did not restore a separate grabbable blade");
            // The authored spawn pose sits 2 cm above the table's physical surface.
            Check(Vector3.Distance(assembly.blade.transform.position,assembly.bladeHome.position)<.03f && assembly.blade.body.velocity.magnitude<.15f,"Reset blade did not settle on the table");
            assembly.handle.GetComponent<Rigidbody>().useGravity=true;
        }
        rig.Pause(); yield return new WaitForSeconds(.1f); Check(!assembly.socket.enabled,"Socket stayed active while paused");
        rig.Resume(); yield return new WaitForSeconds(.2f); Check(assembly.socket.enabled,"Socket did not recover after pause");
        assembly.blade.body.position=new Vector3(4,-1,0); assembly.blade.transform.position=assembly.blade.body.position;
        yield return new WaitForSeconds(.15f); Check(assembly.blade.transform.position.x<3,"Dropped blade was not recovered");
    }
    IEnumerator MoveJaws(HallTool tool,bool isLeft,Vector3 center,Quaternion rotation,Vector3 local)
    {
        var controller=isLeft?rig.leftController:rig.rightController;
        var jaws=tool.jaws.transform;
        for(int i=0;i<4;i++)
        {
            var change=rotation*Quaternion.Inverse(jaws.rotation);
            Pose(isLeft,center+change*(controller.position-jaws.TransformPoint(local)),change*controller.rotation);
            yield return new WaitForSeconds(i==0?.55f:.22f);
            if(Vector3.Distance(jaws.TransformPoint(local),center)<.005f && Quaternion.Angle(jaws.rotation,rotation)<4) break;
        }
        File.AppendAllText(Work+"/drills.txt",stage+" target="+center.ToString("F3")+" jaws="+jaws.TransformPoint(local).ToString("F3")+" held="+tool.Grab.IsHeld()+"\n");
        Check(tool.Grab.IsHeld() && Vector3.Distance(jaws.TransformPoint(local),center)<.012f,"Jaw alignment failed: "+jaws.TransformPoint(local).ToString("F3")+" vs "+center.ToString("F3"));
    }
    IEnumerator StartDrill(Drill kind)
    {
        var d=hall.drills;
        var p=HallRecords.Progress;
        var record=kind==Drill.Assembly?p.assembly:kind==Drill.Transfer?p.transfer:p.cutting;
        int count=record.attempts;
        yield return Click(Button("Drill"+kind));
        Check(d.Selected==kind && d.Record==record && record.attempts==count && !d.Running,"Selecting a tab changed the attempt count");
        yield return Click(Button("StartPractice"));
        hall.StartPractice();
        Check(d.Running && record.attempts==count+1 && !record.lastCompleted,"Duplicate start or missing attempt");
        hall.ResetTools();
        Check(record.attempts==count+1 && !record.lastCompleted,"Reset counted as another attempt");
        Capture("drill-"+kind);
    }
    IEnumerator CheckDrills()
    {
        var p=HallRecords.Progress; int basic=p.attempts, sessions=HallRecords.Records.Count;
        var d=hall.drills;
        int a=p.assembly.completions,t=p.transfer.completions,c=p.cutting.completions;
        File.WriteAllText(Work+"/drills.txt","");
        hall.ShowPractice();
        stage="Assembly via AutoHand PlacePoint, lock and count once";
        yield return StartDrill(Drill.Assembly);
        yield return CheckScalpelAssembly();
        Check(p.assembly.completions==a+1 && p.assembly.lastCompleted && !d.Running,"Repeated assembly double-counted or missing");
        Pass(stage);
        stage="Cotton transfer: wrong release, lift, target drop and persistence";
        yield return StartDrill(Drill.Transfer);
        var forceps=hall.tools[1];
        Pose(false,new Vector3(.25f,1.31f,.32f),Quaternion.identity);
        yield return new WaitForSeconds(.32f);
        yield return GrabTool(forceps,false); yield return new WaitForSeconds(.55f);
        var tip=new Vector3(-.104f,.00746f,-.00028f);
        var angle=Quaternion.Euler(32,0,0)*Quaternion.Euler(0,90,0);
        Trigger(true); yield return new WaitForSeconds(.2f);
        yield return MoveJaws(forceps,false,d.cottonHome.position,angle,tip);
        Check(!d.Carrying && !d.Lifted,"Closed forceps picked up cotton by proximity");
        Trigger(false); yield return new WaitForSeconds(.24f);
        Trigger(true); yield return new WaitForSeconds(.25f);
        Check(d.Carrying && !d.Lifted,"Forceps did not catch the cotton");
        Trigger(false); yield return new WaitForSeconds(.24f);
        Check(d.Running && !d.Carrying && p.transfer.completions==t,"Invalid cotton drop counted");
        Trigger(true); yield return new WaitForSeconds(.2f);
        yield return MoveJaws(forceps,false,d.cottonHome.position+Vector3.up*.105f,angle,tip);
        Check(d.Carrying && d.Lifted && Vector3.Distance(d.cotton.position,d.PinchPoint)<.005f,"Cotton did not follow");
        Capture("cotton-lifted",station:d.cottonStation);
        Trigger(false); yield return new WaitForSeconds(.2f);
        Check(d.Running && !d.Carrying && d.cotton.position==d.cottonHome.position && p.transfer.completions==t,"Off-dish release counted");
        yield return MoveJaws(forceps,false,d.cottonHome.position,angle,tip);
        Trigger(true); yield return new WaitForSeconds(.22f);
        yield return MoveJaws(forceps,false,d.cottonHome.position+Vector3.up*.085f,angle,tip);
        yield return MoveJaws(forceps,false,d.targetDish.position+Vector3.up*.07f,angle,tip);
        Check(d.dishRing.sharedMaterial==d.readyMaterial && p.transfer.completions==t,"No release guard or missing target highlight");
        Trigger(false); yield return new WaitForSeconds(.35f);
        Check(!d.Running && p.transfer.completions==t+1 && p.transfer.lastCompleted && Vector3.Distance(d.cotton.position,d.targetDish.position)<.06f,"Cotton not deposited");
        Grip(false,false); yield return new WaitForSeconds(.22f);
        forceps.Grab.body.useGravity=true; forceps.ResetTool(); Capture("cotton-deposited",station:d.cottonStation);
        Pass(stage);
        stage="Marked thread cut using left grip, misses and pre-closed blades rejected";
        yield return StartDrill(Drill.Cutting);
        Check(!d.cottonStation.gameObject.activeSelf,"Previous drill targets stayed active");
        var scissors=hall.tools[2];
        Pose(true,new Vector3(-.18f,1.3f,.33f),Quaternion.identity);
        Pose(false,new Vector3(.63f,1.46f,.35f),Quaternion.identity);
        yield return new WaitForSeconds(.3f);
        yield return GrabTool(scissors,true); yield return new WaitForSeconds(.55f);
        var bladePoint=new Vector3(-.062f,.0014f,.000046f);
        var cutAngle=Quaternion.Euler(0,90,0);
        yield return MoveJaws(scissors,true,d.cutMark.position+Vector3.up*.064f,cutAngle,bladePoint);
        Trigger(true,true); yield return new WaitForSeconds(.24f);
        yield return MoveJaws(scissors,true,d.cutMark.position,cutAngle,bladePoint);
        Check(d.Running && !d.Cut && p.cutting.completions==c,"Closing elsewhere or moving closed blades cut the thread");
        Trigger(false,true); yield return new WaitForSeconds(.24f);
        Check(d.cutBand.sharedMaterial==d.readyMaterial,"Missing aligned cut feedback");
        Capture("thread-aligned",station:d.cutStation);
        Trigger(true,true); yield return new WaitForSeconds(.4f);
        Check(d.Cut && !d.Running && !d.cutMark.gameObject.activeSelf && p.cutting.completions==c+1 && p.cutting.lastCompleted,"No cut");
        Trigger(false,true); Grip(true,false); yield return new WaitForSeconds(.24f);
        scissors.Grab.body.useGravity=true; scissors.ResetTool(); Capture("thread-cut",station:d.cutStation);
        Capture("drill-results"); Pass(stage);
        stage="Separate drill records, retries, abort and no surgery score";
        var saved=JsonUtility.FromJson<HallProgress>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"hall.json")));
        Check(saved.assembly.lastCompleted && saved.transfer.lastCompleted && saved.cutting.lastCompleted && saved.assembly.completions==a+1 && saved.transfer.completions==t+1 && saved.cutting.completions==c+1,"Drill results not saved");
        int tries=p.cutting.attempts;
        hall.ResetTools();
        Check(!d.cutStation.gameObject.activeSelf && p.cutting.attempts==tries && p.cutting.lastCompleted,"Reset after completion lost or duplicated the cut");
        hall.StartPractice(); yield return new WaitForSeconds(.55f);
        Check(d.Running && !d.Cut && d.cutMark.gameObject.activeSelf,"Reopening did not restore the thread");
        hall.StartPractice(); hall.ShowHome();
        saved=JsonUtility.FromJson<HallProgress>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"hall.json")));
        Check(!d.Running && !d.cutStation.gameObject.activeSelf && saved.cutting.attempts==tries+2 && saved.cutting.completions==c+1 && !saved.cutting.lastCompleted,"Retry or exit counted as completion");
        Check(p.attempts==basic && HallRecords.Records.Count==sessions && p.transfer.lastCompleted && p.assembly.lastCompleted,"Records leaked into other drills or surgery");
        int keep=p.transfer.completions; p.transfer.completions=p.transfer.attempts+1;
        Check(!HallRecords.SaveProgress(),"Invalid drill totals accepted"); p.transfer.completions=keep;
        Check(HallRecords.SaveProgress(),"Could not recover drill save");
        File.AppendAllText(Work+"/drills.txt","Successes: assembly +1, transfer +1, cutting +1. Basic and formal sessions unchanged.\n");
        Pass(stage);
    }
    // Exercise inputs while the same three tracked devices survive scene changes.
    IEnumerator CheckArrivalInput(string leg)
    {
        var player=rig.player;
        var start=player.body.position;
        Check(!HallRigUI.GameplayPaused && !rig.TrackingSuspended && rig.pointer.enabled &&
            player.useMovement && !rig.pauseCanvas.gameObject.activeSelf,leg+" locked on arrival");
        left.primary2DAxis=Vector2.down; Queue(); yield return new WaitForSeconds(.16f);
        left.primary2DAxis=Vector2.zero; Queue(); yield return new WaitForSeconds(.25f);
        float distance=Vector3.ProjectOnPlane(player.body.position-start,Vector3.up).magnitude;
        Check(distance>.025f,leg+" left stick did not move the player");
        player.SetPosition(start);

        // A rig that missed the initial tracking state cannot detect this loss in batch mode.
        right.isTracked=false; Queue(); yield return new WaitForSeconds(.12f);
        Check(rig.TrackingSuspended && !rig.pointer.enabled && !player.useMovement,leg+" missed tracking loss");
        right.isTracked=true; Trigger(true); yield return new WaitForSeconds(.12f);
        Check(rig.TrackingSuspended && !rig.pointer.enabled,leg+" held trigger bypassed release guard");
        Trigger(false); yield return new WaitForSeconds(.2f);
        Check(!HallRigUI.GameplayPaused && rig.pointer.enabled && player.useMovement &&
            !rig.pauseCanvas.gameObject.activeSelf,leg+" did not resume after release");
        File.AppendAllText(Work+"/arrivals.txt",leg+" moved="+distance.ToString("F3")+" m, tracking and release OK\n");
    }

    IEnumerator CheckIntake()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        Check(ui && ui.rig==rig && ui.band && ui.panel,"Missing intake references");
        var session=TrainingSession.Current;
        var record=session.Record;
        var id=record.id;
        var cam=rig.player.headCamera.transform;
        float Distance(Transform stand)=>Vector3.ProjectOnPlane(cam.position-stand.position,Vector3.up).magnitude;
        void Expect(ProcedureIntake.Page p) => Check(ui.Current==p,"Expected "+p+" got "+ui.Current+" "+ui.note.text);
        void Tap(int n=0) => ui.actions[n].onClick.Invoke();
        IEnumerator Press(int n=0,bool leftHand=false)
        {
            var b=ui.actions[n];
            yield return Aim(b,leftHand);
            Trigger(true,leftHand); yield return new WaitForSeconds(.13f);
            var data=FindObjectOfType<AutoInputModule>().GetData(0);
            Check(data.pointerPress==b.gameObject,"Wrong intake press, current ray "+rig.pointer.currTarget+" pressed "+data.pointerPress+" paused "+HallRigUI.GameplayPaused);
            Trigger(false,leftHand); yield return new WaitForSeconds(.13f);
        }

        stage="S05 sustained tracking across scene load, loss, release and locomotion";
        CheckStation(ui.chartStand,ui.panel.transform);
        yield return CheckArrivalInput("S05");
        Check(!ui.Busy,"S05 input did not resume");
        Expect(ProcedureIntake.Page.Chart);
        Pass(stage);

        stage="S05 first view, case key, UI background and missing assessment";
        yield return new WaitForSeconds(.45f);
        Expect(ProcedureIntake.Page.Chart);
        File.WriteAllText(Work+"/intake.txt","Chart cam "+cam.position+" target "+ui.chartStand.position+" panel "+ui.panel.transform.position+" band "+ui.band.position);
        Capture("op-chart",true);
        Check(ui.diagram.GetComponentInChildren<BackDiagram>().GetComponent<CanvasRenderer>(),"Body diagram cannot render");
        Check(!ui.Moving && Distance(ui.chartStand)<.12f && ui.caseLabel.text.Contains("LIP-UB-01"),"Invalid entry pose or case");
        Check(FindObjectsOfType<BoxCollider>().Count(c=>c.name=="IntakeTableSurface")==2,"Missing tabletop colliders");
        Check(FindObjectsOfType<BoxCollider>().Count(c=>c.name=="IntakeFootprint")==6,"Missing furniture bases");
        Check(!record.events.Any(e=>e.step=="S05" && e.kind=="完成"),"Entering auto-completed S05");
        var blank=ui.panel.transform.Find("Background");
        yield return AimAt(blank.TransformPoint(0,320,0));
        Check(rig.pointer.currTarget==blank.gameObject,"Intake panel blank area did not catch ray");
        Trigger(true); yield return new WaitForSeconds(.12f);Trigger(false); yield return new WaitForSeconds(.16f);
        Expect(ProcedureIntake.Page.Chart);
        ui.assessmentComplete=false; Tap(); Expect(ProcedureIntake.Page.Chart); ui.assessmentComplete=true;
        Pass(stage);
        stage="S05 ray selection, wrong target, pause lock and durable save";
        yield return Press(); Expect(ProcedureIntake.Page.Plan); Capture("op-plan",true);
        Tap(1); Expect(ProcedureIntake.Page.Chart);
        Tap(); Tap(); Expect(ProcedureIntake.Page.Goal);
        yield return Press(1); Expect(ProcedureIntake.Page.Goal); Capture("op-goal",true);
        rig.Pause(); yield return null; Tap(); Expect(ProcedureIntake.Page.Goal);
        rig.Resume(); yield return new WaitForSeconds(.25f);
        record.elapsedSeconds=-20; int prior=record.events.Count; Tap();
        Check(record.events.Count==prior && ui.note.text.Contains("保存失败"),"Failed step write was accepted");
        record.elapsedSeconds=record.events.Last().seconds; Expect(ProcedureIntake.Page.Goal);
        yield return Press(); Expect(ProcedureIntake.Page.Ready);
        Check(record.events.Count(e=>e.step=="S05" && e.kind=="完成")==1,"Bad S05 count");
        Pass(stage);
        stage="S06 fade, same session, right hand open question";
        yield return Press(); yield return new WaitForSeconds(.9f);
        Capture("op-bedside",true);
        File.AppendAllText(Work+"/intake.txt","\nBed cam "+cam.position+" target "+ui.bedsideStand.position+" panel "+ui.panel.transform.position+" forward "+cam.forward);
        Expect(ProcedureIntake.Page.Ask);
        Check(Mathf.Abs(cam.position.y-1.65f)<.04f,"Bedside camera height changed to "+cam.position.y);
        CheckStation(ui.bedsideStand,ui.panel.transform);
        Check(Distance(ui.bedsideStand)<.12f && Vector3.Dot(cam.forward,ui.bedsideStand.forward)>.98f && !ui.Moving && !HallRigUI.GameplayPaused,"Bed relocation failed");
        Tap(1); Expect(ProcedureIntake.Page.Ask);
        yield return Press(); Expect(ProcedureIntake.Page.Band);
        Capture("op-answer",true); Pass(stage);

        stage="X01 wrong wristband stops confirmation and requires full recheck";
        ui.bandBirthDate="1999-01-01";
        yield return Aim(ui.wristButton);
        Capture("op-wrist",true,lookAt:ui.wristButton.transform);
        Trigger(true); yield return new WaitForSeconds(.18f); Trigger(false);
        yield return new WaitForSeconds(.2f);
        Expect(ProcedureIntake.Page.Compare); Tap();
        Check(ui.Field==1 && ui.description.text.Contains(ui.bandBirthDate),"Separate wristband date not read");
        Tap(); Expect(ProcedureIntake.Page.Stop); Capture("op-mismatch",true);
        Check(!record.events.Any(e=>e.step=="S06" && e.kind=="完成"),"Conflict was accepted");
        Tap(); Expect(ProcedureIntake.Page.Ask);
        Check(record.id==id && ui.bandBirthDate==ui.birthDate && record.events.Any(e=>e.step=="S06" && e.kind=="纠正"),"Lost correction or session");
        Pass(stage);

        stage="S06 left hand, four comparisons, nurse confirmation and S07 boundary";
        HallRecords.Progress.leftHanded=true;yield return new WaitForSeconds(.3f);
        yield return Press(0,true); Expect(ProcedureIntake.Page.Band); Tap();
        for(int i=0;i<4;i++) { Expect(ProcedureIntake.Page.Compare);Check(ui.Field==i,"Skipped field");Tap(); }
        Expect(ProcedureIntake.Page.Readback);
        Capture("op-readback",true);
        yield return Press(0,true);
        Expect(ProcedureIntake.Page.Finished);
        HallRecords.Progress.leftHanded=false;yield return new WaitForSeconds(.3f);
        Capture("op-confirmed",true);
        Check(ActionLabels(ui).SequenceEqual(new[]{"继续 S07 问询","返回大厅复盘"}),"S06 result must offer continue and return: "+string.Join(",",ActionLabels(ui)));
        var archive=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json")));
        var saved=archive.records.Single(r=>r.id==id);
        Check(saved.status=="进行中" && saved.events.Count(e=>e.step=="S06" && e.kind=="完成")==1 &&
            saved.events.Any(e=>e.step=="S06" && e.kind=="异常") && saved.events.Any(e=>e.step=="S06" && e.kind=="纠正")
            && !saved.events.Any(e=>e.step=="S07" || e.step=="S59"),"Incorrect intake checkpoint on disk");
        File.AppendAllText(Work+"/intake.txt","\n"+string.Join("\n",saved.events.Select(e=>e.step+" "+e.kind+" "+e.message)));
        Pass(stage);
    }
    static string[] ActionLabels(ProcedureIntake ui)=>ui.actions.Where(b=>b.gameObject.activeInHierarchy).Select(b=>b.GetComponentInChildren<Text>(true).text).ToArray();
    // Locate intake buttons by purpose (label), not by their order on the panel.
    Button Action(ProcedureIntake ui,string label)
    {
        var matches=ui.actions.Where(b=>b.gameObject.activeInHierarchy && b.GetComponentInChildren<Text>(true).text.StartsWith(label)).ToArray();
        Check(matches.Length==1,"Expected one intake button '"+label+"', found "+matches.Length+": "+string.Join(",",ActionLabels(ui)));
        return matches[0];
    }
    IEnumerator PressButton(Button b,bool leftHand=false)
    {
        yield return Aim(b,leftHand);
        Trigger(true,leftHand); yield return new WaitForSeconds(.13f);
        var data=FindObjectOfType<AutoInputModule>().GetData(0);
        Check(data.pointerPress==b.gameObject,"Wrong press, current ray "+rig.pointer.currTarget+" pressed "+data.pointerPress+" paused "+HallRigUI.GameplayPaused);
        Trigger(false,leftHand); yield return new WaitForSeconds(.13f);
    }
    IEnumerator CheckHistory()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var pre=ui.preop;
        var record=TrainingSession.Current.Record;
        var id=record.id;
        void Tap(string label)=>Action(ui,label).onClick.Invoke();
        int Count(string step,string kind)=>record.events.Count(e=>e.step==step && e.kind==kind);
        void Expect(PreopCheck.Page p)=>Check(ui.Current==ProcedureIntake.Page.Handoff && pre.Current==p,"Expected S07 "+p+" got "+ui.Current+"/"+pre.Current+" "+ui.note.text);

        stage="S07 opens only after an explicit, saved continue";
        Check(pre && !pre.Active && pre.cards!=null && pre.cards.Length==3,"PreopCheck missing or does not have 3 S07 cards");
        yield return new WaitForSeconds(.6f);
        Check(ui.Current==ProcedureIntake.Page.Finished && !record.events.Any(e=>e.step=="S07"),"S07 started without the player");
        float elapsed=record.elapsedSeconds; record.elapsedSeconds=-20; int prior=record.events.Count;
        Tap("继续 S07");
        Check(ui.Current==ProcedureIntake.Page.Finished && !pre.Active && record.events.Count==prior && ui.note.text.Contains("保存失败"),"Failed save still entered S07");
        record.elapsedSeconds=elapsed;
        yield return PressButton(Action(ui,"继续 S07"));
        Expect(PreopCheck.Page.Menu);
        Check(ActionLabels(ui).SequenceEqual(new[]{"询问：过敏史","询问：用药史","询问：既往史","完成问询"}),"Unexpected S07 menu buttons: "+string.Join(",",ActionLabels(ui)));
        Check(Count("S07","流程")==1 && Count("S07","完成")==0 && ui.stageLabel.text.StartsWith("S07"),"Bad S07 entry record");
        Capture("op-s07-menu",true); Pass(stage);

        stage="S07 per-card state, missing item, out-of-order fill-in preserves prior answers";
        Tap("完成问询"); Expect(PreopCheck.Page.Menu);
        Check(ui.note.text.Contains("漏项") && ui.note.text.Contains(pre.cards[0].label) && ui.note.text.Contains(pre.cards[1].label) && ui.note.text.Contains(pre.cards[2].label) && Count("S07","提示")==1,"Initial missing-item check failed");
        yield return PressButton(Action(ui,"询问：过敏史"));
        Expect(PreopCheck.Page.Answer);
        Check(pre.cards[0].asked && pre.cards[0].answered && !pre.cards[0].needsReview && !pre.cards[0].recorded,"Card 0 state wrong after ask");
        yield return PressButton(Action(ui,"无异常，记录"));
        Expect(PreopCheck.Page.Menu);
        Check(pre.cards[0].Resolved && !pre.cards[1].asked && !pre.cards[2].asked,"Card 0 record affected other cards");
        // Skip card 1 (medication) and ask card 2 with an abnormal answer, then return to menu unresolved.
        pre.cards[1].abnormal=true;
        yield return PressButton(Action(ui,"询问：既往史"));
        Expect(PreopCheck.Page.Answer);
        Tap("返回问询清单"); Expect(PreopCheck.Page.Menu);
        Check(pre.cards[0].Resolved && !pre.cards[1].asked && pre.cards[2].asked && pre.cards[2].answered && !pre.cards[2].recorded,"Per-card independent flags corrupted");
        Tap("完成问询"); Expect(PreopCheck.Page.Menu);
        Check(ui.note.text.Contains("漏项") && ui.note.text.Contains(pre.cards[1].label) && !ui.note.text.Contains(pre.cards[0].label),"Missing-item prompt did not isolate unasked card 1: "+ui.note.text);
        // Fill in the skipped medication card (with abnormal=true) and finish recording card 2, verifying card 0 stays intact.
        Tap("待记录：既往史"); Expect(PreopCheck.Page.Answer); Tap("无异常，记录"); Expect(PreopCheck.Page.Menu);
        Check(pre.cards[0].Resolved && pre.cards[2].Resolved && !pre.cards[1].asked,"Recording card 2 lost card 0");
        Tap("询问：用药史"); Expect(PreopCheck.Page.Answer);
        Check(pre.cards[0].Resolved && pre.cards[2].Resolved && pre.cards[1].asked && pre.cards[1].answered && pre.cards[1].needsReview,"Filling in card 1 altered prior answers");
        Capture("op-s07-answer",true);
        Pass(stage);

        stage="S07 unhandled risk blocks completion, help review, failed save guard and finish";
        Tap("无异常，记录"); Expect(PreopCheck.Page.Answer);
        Check(Count("S07","错误")==1 && !pre.cards[1].recorded && pre.cards[1].needsReview,"Unreviewed abnormal medication answer was accepted");
        Tap("返回问询清单"); Expect(PreopCheck.Page.Menu);
        Check(ActionLabels(ui).SequenceEqual(new[]{"已核实：过敏史","待复核：用药史","已核实：既往史","完成问询"}),"Pending review tag missing on menu: "+string.Join(",",ActionLabels(ui)));
        Tap("完成问询"); Expect(PreopCheck.Page.Menu);
        Check(Count("S07","错误")==2 && ui.note.text.Contains("未处理异常") && ui.note.text.Contains(pre.cards[1].label) && Count("S07","完成")==0,"Complete button bypassed unhandled abnormal answer");
        Tap("待复核：用药史"); Expect(PreopCheck.Page.Answer);
        Tap("有疑点，请求复核"); Expect(PreopCheck.Page.Review);
        Check(Count("S07","求助")==1,"Help request not recorded");
        Capture("op-s07-review",true);
        elapsed=record.elapsedSeconds; record.elapsedSeconds=-20; prior=record.events.Count;
        Tap("按复核意见记录"); Expect(PreopCheck.Page.Review);
        Check(record.events.Count==prior && ui.note.text.Contains("保存失败") && !pre.cards[1].recorded,"Failed S07 save advanced the page");
        record.elapsedSeconds=elapsed;
        Tap("按复核意见记录"); Expect(PreopCheck.Page.Menu);
        Check(pre.cards.All(c=>c.Resolved) && pre.cards[1].reviewed && Count("S07","纠正")==1,"Review result or prior cards not kept");
        // Re-viewing an already verified card must preserve all answers.
        Tap("已核实：过敏史"); Expect(PreopCheck.Page.Answer); Tap("返回问询清单"); Expect(PreopCheck.Page.Menu);
        Check(pre.cards.All(c=>c.Resolved),"Re-opening a card lost its verified state");
        Capture("op-s07-ready",true);
        yield return PressButton(Action(ui,"完成问询"));
        Expect(PreopCheck.Page.Finished);
        Check(ActionLabels(ui).SequenceEqual(new[]{"继续 S08 知情同意","返回大厅复盘"}),"S07 result must offer continue S08 and return: "+string.Join(",",ActionLabels(ui)));
        Capture("op-s07-done",true);
        pre.cards[1].abnormal=false;
        var archive=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json")));
        var saved=archive.records.Single(r=>r.id==id);
        Check(saved.status=="进行中" && saved.events.Count(e=>e.step=="S06" && e.kind=="完成")==1 && saved.events.Count(e=>e.step=="S07" && e.kind=="完成")==1
            && saved.events.Count(e=>e.step=="S07" && e.kind=="流程")==1 && !saved.events.Any(e=>e.step=="S08" || e.step=="S59"),"Incorrect S07 checkpoint on disk");
        File.AppendAllText(Work+"/intake.txt","\n--- S07\n"+string.Join("\n",saved.events.Where(e=>e.step=="S07").Select(e=>e.step+" "+e.kind+" "+e.message)));
        Pass(stage);
    }
    IEnumerator CheckConsent()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var pre=ui.preop;
        var record=TrainingSession.Current.Record;
        var id=record.id;
        void Tap(string label)=>Action(ui,label).onClick.Invoke();
        int Count(string step,string kind)=>record.events.Count(e=>e.step==step && e.kind==kind);
        void Expect(PreopCheck.ConsentPage p)=>Check(ui.Current==ProcedureIntake.Page.Handoff && pre.CurrentStage==PreopCheck.Stage.S08 && pre.CurrentConsent==p,"Expected S08 "+p+" got "+ui.Current+"/"+pre.CurrentStage+"/"+pre.CurrentConsent+" "+ui.note.text);

        stage="S08 opens only after explicit saved continue and syncs bedside board";
        yield return new WaitForSeconds(.45f);
        Check(pre.CurrentStage==PreopCheck.Stage.S07 && pre.Current==PreopCheck.Page.Finished && !record.events.Any(e=>e.step=="S08"),"S08 auto-started");
        float elapsed=record.elapsedSeconds; record.elapsedSeconds=-20; int prior=record.events.Count;
        Tap("继续 S08");
        Check(pre.CurrentStage==PreopCheck.Stage.S07 && record.events.Count==prior && ui.note.text.Contains("保存失败"),"Failed save entered S08");
        record.elapsedSeconds=elapsed;
        yield return PressButton(Action(ui,"继续 S08"));
        Expect(PreopCheck.ConsentPage.Menu);
        Check(ActionLabels(ui).SequenceEqual(new[]{"说明：过程答疑","核对：同意记录","询问：患者意愿","完成同意确认"}),"Unexpected S08 menu buttons: "+string.Join(",",ActionLabels(ui)));
        Check(Count("S08","流程")==1 && Count("S08","完成")==0 && ui.stageLabel.text.StartsWith("S08"),"Bad S08 entry record");
        Check(pre.bedsideBoard && pre.bedsideBoard.Find("Canvas/Title").GetComponent<Text>().text.Contains("S08"),"Bedside board did not sync S08");
        Capture("op-s08-menu",true); Pass(stage);

        stage="S08 sign-only trap blocked, X01 consent record conflict and team correction";
        Tap("完成同意确认"); Expect(PreopCheck.ConsentPage.Menu);
        Check(ui.note.text.Contains("漏项") && Count("S08","提示")==1,"S08 missing-item check failed");
        Tap("询问：患者意愿"); Expect(PreopCheck.ConsentPage.Menu);
        Check(ui.note.text.Contains("信息不足") && Count("S08","提示")==2,"Willingness allowed before explanation");
        yield return PressButton(Action(ui,"核对：同意记录"));
        Expect(PreopCheck.ConsentPage.Form);
        Tap("仅看已签字通过"); Expect(PreopCheck.ConsentPage.Form);
        Check(!pre.consentContentChecked && !pre.consentRecordVerified && Count("S08","错误")==1 && ui.note.text.Contains("仅看「已签字」不能通过"),"Sign-only shortcut passed S08");
        Capture("op-s08-form-trap",true);
        pre.consentSite="前胸";
        Tap("核对记录条款"); Expect(PreopCheck.ConsentPage.FormStop);
        Check(Count("S08","异常")==1 && !pre.consentRecordVerified,"X01 consent conflict not blocked");
        Capture("op-s08-form-stop",true);
        Tap("请求团队复核记录"); Expect(PreopCheck.ConsentPage.Form);
        Check(pre.consentSite==ui.plannedSite && Count("S08","纠正")==1,"Consent X01 correction failed");
        Tap("核对记录条款"); Expect(PreopCheck.ConsentPage.Form);
        Check(pre.consentContentChecked && !pre.consentRecordVerified,"Clause check did not advance form");
        Tap("确认同意记录有效"); Expect(PreopCheck.ConsentPage.Menu);
        Check(pre.consentRecordVerified,"Consent record verification lost");
        Pass(stage);

        stage="S08 explanation Q&A, willingness confirmation, failed save guard and finish";
        Tap("说明：过程答疑"); Expect(PreopCheck.ConsentPage.Explain);
        Tap("催促直接签字不解释"); Expect(PreopCheck.ConsentPage.Explain);
        Check(!pre.consentExplained && Count("S08","错误")==2,"Dismissive explanation passed");
        Capture("op-s08-explain",true);
        yield return PressButton(Action(ui,"说明清醒局麻与伤口"));
        Expect(PreopCheck.ConsentPage.Menu);
        Check(pre.consentExplained && pre.consentRecordVerified,"Explanation lost consent record state");
        Tap("询问：患者意愿"); Expect(PreopCheck.ConsentPage.Willingness);
        Capture("op-s08-willing",true);
        elapsed=record.elapsedSeconds; record.elapsedSeconds=-20; prior=record.events.Count;
        Tap("患者理解并同意继续"); Expect(PreopCheck.ConsentPage.Willingness);
        Check(record.events.Count==prior && !pre.consentWillingnessConfirmed && ui.note.text.Contains("保存失败"),"Failed S08 save advanced willingness");
        record.elapsedSeconds=elapsed;
        Tap("患者理解并同意继续"); Expect(PreopCheck.ConsentPage.Menu);
        Check(pre.consentWillingnessConfirmed,"Willingness not recorded");
        yield return PressButton(Action(ui,"完成同意确认"));
        Expect(PreopCheck.ConsentPage.Finished);
        Check(ActionLabels(ui).SequenceEqual(new[]{"继续 S09 部位标记","返回大厅复盘"}),"S08 result must offer continue S09 and return: "+string.Join(",",ActionLabels(ui)));
        Capture("op-s08-done",true);
        var archive=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json")));
        var saved=archive.records.Single(r=>r.id==id);
        Check(saved.status=="进行中" && saved.events.Count(e=>e.step=="S07" && e.kind=="完成")==1 && saved.events.Count(e=>e.step=="S08" && e.kind=="完成")==1
            && saved.events.Count(e=>e.step=="S08" && e.kind=="流程")==1 && !saved.events.Any(e=>e.step=="S09" || e.step=="S59"),"Incorrect S08 checkpoint on disk");
        File.AppendAllText(Work+"/intake.txt","\n--- S08\n"+string.Join("\n",saved.events.Where(e=>e.step=="S08").Select(e=>e.step+" "+e.kind+" "+e.message)));
        Pass(stage);
    }
    IEnumerator MovePenTip(SkinMarkerPen pen,Vector3 worldTarget,Quaternion worldRotation)
    {
        var controller=rig.rightController;
        for(int i=0;i<4;i++)
        {
            var change=worldRotation*Quaternion.Inverse(pen.transform.rotation);
            Pose(false,worldTarget+change*(controller.position-pen.penTip.position),change*controller.rotation);
            yield return new WaitForSeconds(i==0?.24f:.10f);
            if(Vector3.Distance(pen.penTip.position,worldTarget)<.006f && Quaternion.Angle(pen.transform.rotation,worldRotation)<6f) break;
        }
    }
    IEnumerator CheckSiteMarking()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var pre=ui.preop;
        var record=TrainingSession.Current.Record;
        var id=record.id;
        void Tap(string label)=>Action(ui,label).onClick.Invoke();
        int Count(string step,string kind)=>record.events.Count(e=>e.step==step && e.kind==kind);
        void Expect(PreopCheck.SiteMarkPage p)=>Check(ui.Current==ProcedureIntake.Page.Handoff && pre.CurrentStage==PreopCheck.Stage.S09 && pre.CurrentSiteMark==p,"Expected S09 "+p+" got "+ui.Current+"/"+pre.CurrentStage+"/"+pre.CurrentSiteMark+" "+ui.note.text);

        stage="S09 unified patient coordinate frame, calibrated anchors and explicit continue";
        yield return new WaitForSeconds(.4f);
        Check(pre.CurrentStage==PreopCheck.Stage.S08 && pre.CurrentConsent==PreopCheck.ConsentPage.Finished && !record.events.Any(e=>e.step=="S09"),"S09 auto-started");
        float elapsed=record.elapsedSeconds; record.elapsedSeconds=-20; int prior=record.events.Count;
        Tap("继续 S09");
        Check(pre.CurrentStage==PreopCheck.Stage.S08 && record.events.Count==prior && ui.note.text.Contains("保存失败"),"Failed save entered S09");
        record.elapsedSeconds=elapsed;
        yield return PressButton(Action(ui,"继续 S09"));
        Expect(PreopCheck.SiteMarkPage.Region);
        Check(Count("S09","流程")==1 && Count("S09","完成")==0 && ui.stageLabel.text.StartsWith("S09"),"Bad S09 entry record");
        var pRoot=pre.patientReferenceRoot; var sRoot=pre.operationSiteRoot;
        Check(pRoot && sRoot && Vector3.Distance(pRoot.lossyScale,Vector3.one)<.001f && Vector3.Distance(sRoot.lossyScale,Vector3.one)<.001f,"Patient or site root non-uniformly scaled");
        Check(ui.band.IsChildOf(pRoot) && pre.backPatch.IsChildOf(sRoot) && pre.inkTrail && !pre.inkTrail.useWorldSpace,"Wristband, patch or ink trail not unified under PatientReferenceRoot");
        Check(pre.incisionAnchor.IsChildOf(sRoot) && pre.lipomaAnchor.IsChildOf(sRoot) && pre.closureAnchor.IsChildOf(sRoot) && pre.dressingAnchor.IsChildOf(sRoot)
            && Vector3.Distance(pre.incisionAnchor.localPosition,pre.closureAnchor.localPosition)>.005f,"State anchors not calibrated");
        Capture("op-s09-region",true); Pass(stage);

        stage="S09 wrong site rejected, wrong-zone touch rejected and empty-hand palpation";
        Tap("腰背部下方区域"); Expect(PreopCheck.SiteMarkPage.Region);
        Check(Count("S09","错误")==1 && !pre.siteRegionConfirmed,"Wrong site region passed");
        yield return PressButton(Action(ui,"上背部浅表包块区"));
        Expect(PreopCheck.SiteMarkPage.Palpate);
        var wrongTouch=sRoot.TransformPoint(new Vector3(0f,.022f,-.20f));
        yield return TouchWithIndex(false,sRoot,wrongTouch);
        Check(!pre.lesionPalpated && PreopCheck.SiteMarkPage.Palpate==pre.CurrentSiteMark && Count("S09","提示")>=1,"Wrong-zone palpation passed or gave no hint");
        Capture("op-s09-palpate",true);
        // Lift off and approach the marked point from above, without dragging through the back.
        var lesionTouch=pre.lipomaAnchor.position+sRoot.up*.018f;
        Pose(false,rig.rightController.position+sRoot.up*.12f,sRoot.rotation);
        yield return new WaitForSeconds(.25f);
        Pose(false,lesionTouch+sRoot.up*.28f,sRoot.rotation);
        yield return new WaitForSeconds(.3f);
        Check(!pre.lesionPalpated,"Hovering above the marked point triggered palpation");
        yield return TouchWithIndex(false,sRoot,lesionTouch);
        float waitUntil=Time.realtimeSinceStartup+2.2f;
        while(!pre.lesionPalpated && Time.realtimeSinceStartup<waitUntil) yield return null;
        Check(pre.lesionPalpated,"Physical empty-hand palpation did not detect upper-back lesion");
        Expect(PreopCheck.SiteMarkPage.Draw);
        Pass(stage);

        stage="S09 marker pen grab, air-wave and wrong-zone stroke rejected";
        Tap("确认部位标记完成"); Expect(PreopCheck.SiteMarkPage.Draw);
        Check(!pre.SiteMarkCompleted && pre.CoveredCount==0,"Incomplete mark allowed completion");
        var pen=pre.markerPen;
        Check(pen && pen.penTip,"TeachingMarkerPen missing");
        CheckReach(pen.transform,pre.lipomaAnchor);
        // Lift the empty hand away from the patient's back mesh into clear air above the marker stand before grabbing.
        var camEye=rig.player.headCamera.transform;
        Pose(false,camEye.position+camEye.rotation*new Vector3(.22f,-.32f,.34f),camEye.rotation);
        yield return new WaitForSeconds(.3f);
        yield return GrabObject(pen.Grab,false);
        Quaternion penDown=Quaternion.LookRotation(-sRoot.up,sRoot.forward);
        // Air-wave 6 cm above the lesion surface across the entire template: must add 0 points and 0 checkpoints.
        foreach(float z in new[]{-.024f,0f,.024f})
            yield return MovePenTip(pen,sRoot.TransformPoint(new Vector3(0f,pre.SurfaceHeight(0f,z)+.060f,z)),penDown);
        Check(pre.CoveredCount==0 && pre.InkPointCount==0,"Air-waving marker pen produced surface strokes");
        // Wrong-zone contact on skin outside the lesion corridor: must add 0 points and record an error.
        int errorsBefore=Count("S09","错误");
        yield return MovePenTip(pen,sRoot.TransformPoint(new Vector3(.065f,pre.SurfaceHeight(.065f,.065f)+.005f,.065f)),penDown);
        yield return new WaitForSeconds(.15f);
        Check(pre.CoveredCount==0 && pre.InkPointCount==0 && Count("S09","错误")>errorsBefore,"Wrong-zone pen stroke was accepted");
        Capture("op-s09-wrongzone",true);
        Pass(stage);

        stage="S09 5-point surface stroke, release guard and zero-drift under posture/bed movement";
        for(int step=0;step<=8;step++)
        {
            float z=Mathf.Lerp(-.024f,.024f,step/8f);
            Vector3 target=sRoot.TransformPoint(new Vector3(0f,pre.SurfaceHeight(0f,z)+.005f,z));
            yield return MovePenTip(pen,target,penDown);
        }
        Check(pre.CoveredCount==5 && pre.markCompleted && pre.InkPointCount>=5,"Valid template sweep did not complete 5/5 checkpoints: covered="+pre.CoveredCount+" pts="+pre.InkPointCount);
        Capture("op-s09-drawing",true);
        // Still holding the pen: completion must be blocked until released.
        Tap("确认部位标记完成"); Expect(PreopCheck.SiteMarkPage.Draw);
        Check(!pre.SiteMarkCompleted && ui.note.text.Contains("放回"),"Completion allowed while still holding marker pen");
        // Lift the held pen off the patient's back over the marker stand before opening fingers to release.
        var eye=rig.player.headCamera.transform;
        Pose(false,pen.home.position+new Vector3(0f,.14f,.06f),eye.rotation);
        yield return new WaitForSeconds(.3f);
        Grip(false,false); yield return new WaitForSeconds(.25f);
        Check(!pen.IsHeld,"Marker pen did not release");
        pen.ReturnToStand();
        // Return right hand to comfortable bedside UI aiming region.
        Pose(false,eye.position+eye.rotation*new Vector3(.2f,-.25f,.4f),eye.rotation);
        yield return new WaitForSeconds(.25f);

        // Simulate S10 posture tilt + S11 bed height elevation on PatientReferenceRoot and verify zero mark/wristband drift.
        Vector3 midLocal=pre.inkTrail.GetPosition(pre.inkTrail.positionCount/2);
        Vector3 origPos=pRoot.position; Quaternion origRot=pRoot.rotation;
        float distToLesionBefore=Vector3.Distance(sRoot.TransformPoint(midLocal),pre.lesionDome.position);
        float bandDistBefore=Vector3.Distance(ui.band.position,pre.lesionDome.position);
        pRoot.SetPositionAndRotation(origPos+new Vector3(0f,.12f,0f),origRot*Quaternion.Euler(4f,-6f,3f));
        Physics.SyncTransforms();
        float distToLesionAfter=Vector3.Distance(sRoot.TransformPoint(pre.inkTrail.GetPosition(pre.inkTrail.positionCount/2)),pre.lesionDome.position);
        float bandDistAfter=Vector3.Distance(ui.band.position,pre.lesionDome.position);
        pRoot.SetPositionAndRotation(origPos,origRot);
        Physics.SyncTransforms();
        Check(Mathf.Abs(distToLesionAfter-distToLesionBefore)<.0001f && Mathf.Abs(bandDistAfter-bandDistBefore)<.0001f,
            "Surface mark or wristband drifted when moving/rotating patient: markDelta="+Mathf.Abs(distToLesionAfter-distToLesionBefore)+" bandDelta="+Mathf.Abs(bandDistAfter-bandDistBefore));

        elapsed=record.elapsedSeconds; record.elapsedSeconds=-20; prior=record.events.Count;
        Tap("确认部位标记完成"); Expect(PreopCheck.SiteMarkPage.Draw);
        Check(record.events.Count==prior && !pre.SiteMarkCompleted && ui.note.text.Contains("保存失败"),"Failed S09 save advanced completion");
        record.elapsedSeconds=elapsed;
        yield return PressButton(Action(ui,"确认部位标记完成"));
        Expect(PreopCheck.SiteMarkPage.Finished);
        Check(pre.SiteMarkCompleted && pre.inkTrail.positionCount>=5 && ActionLabels(ui).SequenceEqual(new[]{"继续 S10 摆位与遮盖","返回大厅复盘"}),"S09 finished state invalid");
        Capture("op-s09-done",true);
        var archive=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json")));
        var saved=archive.records.Single(r=>r.id==id);
        Check(saved.status=="进行中" && saved.events.Count(e=>e.step=="S09" && e.kind=="完成")==1
            && saved.events.Count(e=>e.step=="S09" && e.kind=="流程")==1 && !saved.events.Any(e=>e.step=="S10" || e.step=="S59"),"Incorrect S09 checkpoint on disk");
        File.AppendAllText(Work+"/intake.txt","\n--- S09\n"+string.Join("\n",saved.events.Where(e=>e.step=="S09").Select(e=>e.step+" "+e.kind+" "+e.message)));
        Pass(stage);
    }
    IEnumerator PlaceSupplyItem(Grabbable item,PlacePoint socket)
    {
        var camEye=rig.player.headCamera.transform;
        var hand=rig.player.handRight;
        Pose(false,camEye.position+camEye.rotation*new Vector3(.22f,-.30f,.38f),camEye.rotation);
        yield return new WaitForSeconds(.28f);
        // Orient the cushion's thin Z axis along palm.forward with a clean 3 cm air gap so it never overlaps hand colliders.
        var rb=item.GetComponent<Rigidbody>();
        rb.useGravity=false;
        Quaternion cushionRot=Quaternion.LookRotation(hand.palmTransform.forward,hand.palmTransform.up);
        float halfZ=item.transform.lossyScale.z*.5f;
        Vector3 spawnPos=hand.palmTransform.position+hand.palmTransform.forward*(halfZ+.032f);
        item.transform.SetPositionAndRotation(spawnPos,cushionRot);
        rb.position=spawnPos; rb.rotation=cushionRot; rb.velocity=rb.angularVelocity=Vector3.zero;
        Physics.SyncTransforms(); yield return new WaitForFixedUpdate();
        hand.highlighter.ClearHighlights(); hand.highlighter.UpdateHighlight(true,true);
        Grip(false,true);
        float until=Time.realtimeSinceStartup+2.5f;
        while((hand.holdingObj!=item || !item.GetHeldBy().Contains(hand)) && Time.realtimeSinceStartup<until) yield return null;
        File.WriteAllText(Work+"/grab-state.txt",stage+" hand="+hand.palmTransform.position+" tool="+item.transform.position+" held="+(hand.holdingObj?hand.holdingObj.name:"none"));
        Check(hand.holdingObj==item && item.GetHeldBy().Contains(hand),"Controller grip did not grab "+item.name);

        var controller=rig.rightController;
        for(int i=0;i<5 && socket.placedObject!=item;i++)
        {
            Vector3 offset=controller.position-item.transform.position;
            Pose(false,socket.transform.position+offset,controller.rotation);
            yield return new WaitForSeconds(.22f);
        }
        Grip(false,false);
        yield return new WaitForSeconds(.15f);
        Check(socket.placedObject==item && !item.IsHeld(),"PlacePoint did not snap and release "+item.name);
        Pose(false,camEye.position+camEye.rotation*new Vector3(.2f,-.25f,.4f),camEye.rotation);
        yield return new WaitForSeconds(.22f);
    }
    IEnumerator CheckPositioning()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var pre=ui.preop;
        var record=TrainingSession.Current.Record;
        var id=record.id;
        var cam=rig.player.headCamera.transform;
        void Tap(string label)=>Action(ui,label).onClick.Invoke();
        int Count(string step,string kind)=>record.events.Count(e=>e.step==step && e.kind==kind);
        void Expect(PreopCheck.PositioningPage p)=>Check(ui.Current==ProcedureIntake.Page.Handoff && pre.CurrentStage==PreopCheck.Stage.S10 && pre.CurrentPositioning==p,"Expected S10 "+p+" got "+ui.Current+"/"+pre.CurrentStage+"/"+pre.CurrentPositioning+" "+ui.note.text);

        stage="S10 explicit continue, stowed initial state and nurse posture switch without HMD jump";
        yield return new WaitForSeconds(.4f);
        Check(pre.CurrentStage==PreopCheck.Stage.S09 && pre.CurrentSiteMark==PreopCheck.SiteMarkPage.Finished && !record.events.Any(e=>e.step=="S10"),"S10 auto-started");
        float elapsed=record.elapsedSeconds; record.elapsedSeconds=-20; int prior=record.events.Count;
        Tap("继续 S10");
        Check(pre.CurrentStage==PreopCheck.Stage.S09 && record.events.Count==prior && ui.note.text.Contains("保存失败"),"Failed save entered S10");
        record.elapsedSeconds=elapsed;
        yield return PressButton(Action(ui,"继续 S10"));
        Expect(PreopCheck.PositioningPage.Setup);
        Check(Count("S10","流程")==1 && Count("S10","完成")==0 && ui.stageLabel.text.StartsWith("S10"),"Bad S10 entry record");
        Check(pre.lowerBodyCoverExpanded && !pre.lowerBodyCoverExpanded.activeSelf && !pre.headSupportSocket.enabled,"S10 props not stowed initially");
        Tap("直接询问舒适度"); Expect(PreopCheck.PositioningPage.Setup);
        Check(Count("S10","提示")==1 && !pre.postureAdjusted,"Comfort inquiry allowed before posture switch");

        Vector3 camBefore=cam.position; Quaternion camRotBefore=cam.rotation;
        Vector3 patientBefore=pre.patientReferenceRoot.position;
        Vector3 sRootMid=pre.inkTrail.GetPosition(pre.inkTrail.positionCount/2);
        float markToLesionBefore=Vector3.Distance(pre.operationSiteRoot.TransformPoint(sRootMid),pre.lesionDome.position);
        float bandToLesionBefore=Vector3.Distance(ui.band.position,pre.lesionDome.position);

        yield return PressButton(Action(ui,"请护士配合调整俯卧位"));
        yield return new WaitForSeconds(.55f);
        Check(pre.postureAdjusted && !pre.postureTransitioning && Vector3.Distance(pre.patientReferenceRoot.position,patientBefore)>.015f,"Nurse posture switch did not move patient");
        Check(Vector3.Distance(cam.position,camBefore)<.0001f && Quaternion.Angle(cam.rotation,camRotBefore)<.05f,"Posture switch forcibly moved HMD camera");
        float markToLesionAfter=Vector3.Distance(pre.operationSiteRoot.TransformPoint(pre.inkTrail.GetPosition(pre.inkTrail.positionCount/2)),pre.lesionDome.position);
        float bandToLesionAfter=Vector3.Distance(ui.band.position,pre.lesionDome.position);
        Check(Mathf.Abs(markToLesionAfter-markToLesionBefore)<.0001f && Mathf.Abs(bandToLesionAfter-bandToLesionBefore)<.0001f,"Mark or wristband drifted during nurse posture switch");
        Capture("op-s10-posture",true);
        Pass(stage);

        CheckReach(pre.headSupportHome,pre.limbSupportHome,pre.coverHome,pre.headSupportSocket.transform,pre.limbSupportSocket.transform,pre.privacyCoverSocket.transform);
        stage="S10 PlacePoint supports, missing-one-support prompt and non-sterile privacy cover";
        rig.Pause(); yield return new WaitForSeconds(.1f);
        Check(!pre.headSupportSocket.enabled && !pre.limbSupportSocket.enabled && !pre.privacyCoverSocket.enabled,"S10 sockets stayed active while paused");
        rig.Resume(); yield return new WaitForSeconds(.25f);
        Check(pre.headSupportSocket.enabled,"S10 sockets did not recover after pause");

        // Place ONLY head support, intentionally omitting limb support to verify explicit missing-support prompt.
        yield return PlaceSupplyItem(pre.headSupport,pre.headSupportSocket);
        Check(pre.headSupportPlaced && !pre.limbSupportPlaced && pre.headSupport.transform.IsChildOf(pre.patientReferenceRoot),"Head support placement invalid");
        Tap("询问患者舒适度"); Expect(PreopCheck.PositioningPage.Setup);
        Check(ui.note.text.Contains("支撑遗漏") && ui.note.text.Contains("前臂支撑垫") && !ui.note.text.Contains("头部支撑垫"),"Missing single support was not clearly identified: "+ui.note.text);
        Capture("op-s10-missing-support",true);

        // Place second support, then verify privacy cover prompt explicitly distinguishes from S21 sterile drape.
        yield return PlaceSupplyItem(pre.limbSupport,pre.limbSupportSocket);
        Check(pre.limbSupportPlaced && pre.limbSupport.transform.IsChildOf(pre.patientReferenceRoot),"Limb support placement invalid");
        Tap("询问患者舒适度"); Expect(PreopCheck.PositioningPage.Setup);
        Check(ui.note.text.Contains("隐私未遮盖") && ui.note.text.Contains("S21"),"Missing privacy cover or S21 distinction not shown: "+ui.note.text);

        // Place folded privacy cover -> unfolds LowerBodyCover_StaticPlaceholder while keeping upper-back mark exposed.
        yield return PlaceSupplyItem(pre.foldedPrivacyCover,pre.privacyCoverSocket);
        Check(pre.privacyCoverPlaced && pre.lowerBodyCoverExpanded.activeSelf && pre.lowerBodyCoverExpanded.transform.IsChildOf(pre.patientReferenceRoot)
            && pre.inkTrail.gameObject.activeInHierarchy && pre.inkTrail.positionCount>=5,"Privacy cover expansion or upper-back mark exposure failed");
        Capture("op-s10-placed",true);
        Pass(stage);

        stage="S10 patient discomfort relief, failed save guard and completion";
        pre.patientDiscomfort=true;
        Tap("询问患者舒适度"); Expect(PreopCheck.PositioningPage.Comfort);
        Capture("op-s10-discomfort",true);
        Tap("忽略不适，直接继续"); Expect(PreopCheck.PositioningPage.Comfort);
        Check(Count("S10","错误")==1 && !pre.PositioningCompleted,"Ignored patient discomfort passed S10");
        Tap("请护士配合微调减压"); Expect(PreopCheck.PositioningPage.Comfort);
        Check(!pre.patientDiscomfort && Count("S10","纠正")==1,"Discomfort relief not recorded");

        elapsed=record.elapsedSeconds; record.elapsedSeconds=-20; prior=record.events.Count;
        Tap("确认舒适并完成摆位"); Expect(PreopCheck.PositioningPage.Comfort);
        Check(record.events.Count==prior && !pre.PositioningCompleted && ui.note.text.Contains("保存失败"),"Failed S10 save advanced completion");
        record.elapsedSeconds=elapsed;
        yield return PressButton(Action(ui,"确认舒适并完成摆位"));
        Expect(PreopCheck.PositioningPage.Finished);
        Check(pre.PositioningCompleted && pre.comfortConfirmed && ActionLabels(ui).SequenceEqual(new[]{"继续 S11 工作区核查","返回大厅复盘"}),"S10 finished state invalid");
        Capture("op-s10-done",true);
        var archive=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json")));
        var saved=archive.records.Single(r=>r.id==id);
        Check(saved.status=="进行中" && saved.events.Count(e=>e.step=="S10" && e.kind=="完成")==1
            && saved.events.Count(e=>e.step=="S10" && e.kind=="流程")==1 && !saved.events.Any(e=>e.step=="S11" || e.step=="S59"),"Incorrect S10 checkpoint on disk");
        File.AppendAllText(Work+"/intake.txt","\n--- S10\n"+string.Join("\n",saved.events.Where(e=>e.step=="S10").Select(e=>e.step+" "+e.kind+" "+e.message)));
        Pass(stage);
    }
    IEnumerator CheckWorkspace()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var pre=ui.preop;
        var record=TrainingSession.Current.Record;
        var id=record.id;
        var eye=rig.player.headCamera.transform;
        void Tap(string label)=>Action(ui,label).onClick.Invoke();
        int Count(string step,string kind)=>record.events.Count(e=>e.step==step && e.kind==kind);
        void Expect(PreopCheck.WorkspacePage p)=>Check(ui.Current==ProcedureIntake.Page.Handoff && pre.CurrentStage==PreopCheck.Stage.S11 && pre.CurrentWorkspace==p,"Expected S11 "+p+" got "+ui.Current+"/"+pre.CurrentStage+"/"+pre.CurrentWorkspace+" "+ui.note.text);

        stage="S11 automatic nurse lighting, no manual lamp control, 3D beam occlusion block";
        yield return new WaitForSeconds(.4f);
        Check(pre.CurrentStage==PreopCheck.Stage.S10 && pre.CurrentPositioning==PreopCheck.PositioningPage.Finished && !record.events.Any(e=>e.step=="S11"),"S11 auto-started");
        float elapsed=record.elapsedSeconds; record.elapsedSeconds=-20; int prior=record.events.Count;
        Tap("继续 S11");
        Check(pre.CurrentStage==PreopCheck.Stage.S10 && record.events.Count==prior && ui.note.text.Contains("保存失败"),"Failed save entered S11");
        record.elapsedSeconds=elapsed;
        yield return PressButton(Action(ui,"继续 S11"));
        Expect(PreopCheck.WorkspacePage.Adjust);
        Check(Count("S11","流程")==1 && pre.LightingValid && pre.surgicalSpotLight.enabled && pre.LightSpotError<.002f,
            "Nurse did not focus the light on entry");
        Check(ActionLabels(ui).SequenceEqual(new[]{"下一步：分区","床高 +2.5cm","床高 -2.5cm"}) &&
            !GameObject.Find("SurgicalLightHandle") && ui.description.text.Contains("护士已对准"),"Manual lamp interaction is still active");
        Capture("op-s11-initial",true);
        Tap("下一步：分区"); Expect(PreopCheck.WorkspacePage.Adjust);
        Check(ui.note.text.Contains("台高待校准"),"Automatic light bypassed the bed check");
        var hand=rig.player.handRight;

        // Real 3D physical collider occlusion block along the light beam.
        var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);
        blocker.name="TemporaryBeamOccluder";
        blocker.transform.position=Vector3.Lerp(pre.lightHeadPivot.position,pre.lipomaAnchor.position,.55f);
        blocker.transform.localScale=new Vector3(.18f,.05f,.18f);
        // Exercise the full hit buffer with exempt patient colliders and one real obstacle.
        var exempt=new GameObject("IgnoredBeamColliders");
        exempt.transform.position=blocker.transform.position;
        exempt.transform.SetParent(pre.patientReferenceRoot,true);
        for(int i=0;i<20;i++) exempt.AddComponent<SphereCollider>().radius=.025f;
        Physics.SyncTransforms();
        Check(pre.LightBeamOccluded && !pre.LightingValid,"3D collider in light beam was not detected as occlusion");
        Tap("下一步：分区"); Expect(PreopCheck.WorkspacePage.Adjust);
        Check(ui.note.text.Contains("视野被遮挡"),"Occluded light beam was allowed");
        Destroy(blocker); yield return null; Physics.SyncTransforms();
        Check(!pre.LightBeamOccluded && pre.LightingValid,"Removing beam occluder did not restore lighting");
        Destroy(exempt);
        Pass(stage);

        stage="S11 synchronous bed height adjustment and left/right table reachability";
        float bedY0=pre.surgicalBed.position.y, patY0=pre.patientReferenceRoot.position.y, bandY0=ui.band.position.y;
        float headPadY0=pre.headSupport.transform.position.y, limbPadY0=pre.limbSupport.transform.position.y, coverY0=pre.lowerBodyCoverExpanded.transform.position.y;
        Vector3 midInk=pre.inkTrail.GetPosition(pre.inkTrail.positionCount/2);
        float inkDist0=Vector3.Distance(pre.operationSiteRoot.TransformPoint(midInk),pre.lesionDome.position);

        Tap("床高 -2.5cm"); Tap("床高 -2.5cm"); Tap("床高 +2.5cm");
        const float expectedDelta=-.025f;
        Check(Mathf.Abs(pre.bedHeightOffset-expectedDelta)<.0001f && pre.bedHeightAdjusted,"Bed height offset wrong");
        Check(Mathf.Abs((pre.surgicalBed.position.y-bedY0)-expectedDelta)<.0002f
            && Mathf.Abs((pre.patientReferenceRoot.position.y-patY0)-expectedDelta)<.0002f
            && Mathf.Abs((ui.band.position.y-bandY0)-expectedDelta)<.0002f
            && Mathf.Abs((pre.headSupport.transform.position.y-headPadY0)-expectedDelta)<.0002f
            && Mathf.Abs((pre.limbSupport.transform.position.y-limbPadY0)-expectedDelta)<.0002f
            && Mathf.Abs((pre.lowerBodyCoverExpanded.transform.position.y-coverY0)-expectedDelta)<.0002f,"Bed, patient, supports, cover or wristband did not elevate synchronously");
        Check(pre.LightingValid && pre.LightSpotError<.002f,"Lamp lost focus after bed height adjustment");
        Check(!pre.bedFootprint || Mathf.Abs(pre.bedFootprint.position.y-.06f)<.001f,"Bed floor blocker lifted off floor");
        float inkDist1=Vector3.Distance(pre.operationSiteRoot.TransformPoint(pre.inkTrail.GetPosition(pre.inkTrail.positionCount/2)),pre.lesionDome.position);
        Check(Mathf.Abs(inkDist1-inkDist0)<.0001f,"S09 surface mark drifted after bed height adjustment");

        // Before dual-hand reachability check, transition is blocked.
        Tap("下一步：分区"); Expect(PreopCheck.WorkspacePage.Adjust);
        Check(ui.note.text.Contains("可达性待测"),"Unverified table reachability passed");

        // Left hand reaches InstrumentReachTarget on D_InstrumentCart; right hand reaches HandoffReachTarget on E_HandoffAndSharps.
        CheckReach(pre.instrumentReachTarget,pre.handoffReachTarget);
        var leftHand=rig.player.handLeft;
        Vector3 lOff=rig.leftController.position-leftHand.palmTransform.position;
        Pose(true,pre.instrumentReachTarget.position+lOff,eye.rotation);
        float reachDeadline=Time.realtimeSinceStartup+1.8f;
        while(!pre.leftReachConfirmed && Time.realtimeSinceStartup<reachDeadline) yield return null;
        Check(pre.leftReachConfirmed,"Left hand could not naturally reach D_InstrumentCart target");

        Vector3 rOff=rig.rightController.position-hand.palmTransform.position;
        Pose(false,pre.handoffReachTarget.position+rOff,eye.rotation);
        reachDeadline=Time.realtimeSinceStartup+1.8f;
        while(!pre.rightReachConfirmed && Time.realtimeSinceStartup<reachDeadline) yield return null;
        Check(pre.rightReachConfirmed,"Right hand could not naturally reach E_HandoffAndSharps target");

        Pose(true,eye.position+eye.rotation*new Vector3(-.22f,-.30f,.34f),eye.rotation);
        Pose(false,eye.position+eye.rotation*new Vector3(.2f,-.25f,.4f),eye.rotation);
        yield return new WaitForSeconds(.28f);
        Capture("op-s11-adjust-ready",true);
        Pass(stage);

        stage="S11 workspace zone boundaries, sterile contact rule, failed save guard and finish";
        yield return PressButton(Action(ui,"下一步：分区"));
        Expect(PreopCheck.WorkspacePage.Zones);
        Check(pre.zoneBoundaryMarkers!=null && pre.zoneBoundaryMarkers.All(m=>m && m.activeSelf==ui.Guided),"Zone boundary guides do not match mode");
        Capture("op-s11-zones",true);

        Tap("穿戴后自取外围物品"); Expect(PreopCheck.WorkspacePage.Zones);
        Check(!pre.WorkspaceCompleted && ui.note.text.Contains("分区规则错误"),"Wrong sterile peripheral rule passed");

        elapsed=record.elapsedSeconds; record.elapsedSeconds=-20; prior=record.events.Count;
        Tap("无菌区外请护士配合"); Expect(PreopCheck.WorkspacePage.Zones);
        Check(record.events.Count==prior && !pre.WorkspaceCompleted && ui.note.text.Contains("保存失败"),"Failed S11 save advanced completion");
        record.elapsedSeconds=elapsed;
        yield return PressButton(Action(ui,"无菌区外请护士配合"));
        Expect(PreopCheck.WorkspacePage.Finished);
        Check(pre.WorkspaceCompleted && pre.zoneRuleConfirmed && ActionLabels(ui).SequenceEqual(new[]{"继续 S12 首次核查","返回大厅复盘"}),"S11 finished state invalid");
        Capture("op-s11-done",true);
        var archive=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json")));
        var saved=archive.records.Single(r=>r.id==id);
        Check(saved.status=="进行中" && saved.events.Count(e=>e.step=="S11" && e.kind=="完成")==1
            && saved.events.Count(e=>e.step=="S11" && e.kind=="流程")==1 && !saved.events.Any(e=>e.step=="S12" || e.step=="S59"),"Incorrect S11 checkpoint on disk");
        File.AppendAllText(Work+"/intake.txt","\n--- S11\n"+string.Join("\n",saved.events.Where(e=>e.step=="S11").Select(e=>e.step+" "+e.kind+" "+e.message)));
        Pass(stage);
    }
    IEnumerator CheckSignIn()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var pre=ui.preop;
        var record=TrainingSession.Current.Record;
        var id=record.id;
        var eye=rig.player.headCamera.transform;
        void Tap(string label)=>Action(ui,label).onClick.Invoke();
        int Count(string step,string kind)=>record.events.Count(e=>e.step==step && e.kind==kind);
        void Expect(PreopCheck.SignInPage p)=>Check(ui.Current==ProcedureIntake.Page.Handoff && pre.CurrentStage==PreopCheck.Stage.S12 && pre.CurrentSignIn==p,"Expected S12 "+p+" got "+ui.Current+"/"+pre.CurrentStage+"/"+pre.CurrentSignIn+" "+ui.note.text);

        stage="S12 explicit continue, locked C_PreparationArea baseline, time-wait non-auto-pass and stop-hands guard";
        yield return new WaitForSeconds(.35f);
        Check(pre.CurrentStage==PreopCheck.Stage.S11 && pre.CurrentWorkspace==PreopCheck.WorkspacePage.Finished && !record.events.Any(e=>e.step=="S12"),"S12 auto-started");
        Check(!pre.PreparationAreaUnlocked && pre.preparedSupplyPack && !pre.preparedSupplyPack.activeSelf
            && pre.preparationReadyBeacon && !pre.preparationReadyBeacon.activeSelf,"C_PreparationArea was unlocked before S12 Sign In");

        float elapsed=record.elapsedSeconds; record.elapsedSeconds=-20; int prior=record.events.Count;
        Tap("继续 S12");
        Check(pre.CurrentStage==PreopCheck.Stage.S11 && record.events.Count==prior && ui.note.text.Contains("保存失败"),"Failed save entered S12");
        record.elapsedSeconds=elapsed;
        yield return PressButton(Action(ui,"继续 S12"));
        Expect(PreopCheck.SignInPage.Menu);
        Check(Count("S12","流程")==1 && Count("S12","完成")==0 && ui.stageLabel.text.StartsWith("S12"),"Bad S12 entry record");
        Capture("op-s12-initial",true);

        // Waiting alone must never auto-confirm any Sign In item or unlock C_PreparationArea.
        yield return new WaitForSeconds(.55f);
        Check(pre.ConfirmedValidCount==0 && !pre.SignInCompleted && !pre.PreparationAreaUnlocked,"S12 progressed merely by waiting");

        // Stop-hands guard: holding the bedside marker pen must block entering Sign In readback.
        Pose(false,eye.position+eye.rotation*new Vector3(.22f,-.32f,.34f),eye.rotation);
        yield return new WaitForSeconds(.25f);
        yield return GrabObject(pre.markerPen.Grab,false);
        Tap("读回：身份术式"); Expect(PreopCheck.SignInPage.Menu);
        Check(ui.note.text.Contains("停手") && Count("S12","错误")>=1,"Holding an item did not block S12 Sign In readback");
        Pose(false,pre.markerPen.home.position+new Vector3(0f,.14f,.06f),eye.rotation);
        yield return new WaitForSeconds(.25f);
        Grip(false,false); yield return new WaitForSeconds(.2f);
        pre.markerPen.ReturnToStand();
        Pose(false,eye.position+eye.rotation*new Vector3(.2f,-.25f,.4f),eye.rotation);
        yield return new WaitForSeconds(.22f);
        Pass(stage);

        stage="S12 X01 conflict block & team correction, plus deliberate missing-item block";
        // Inject X01 wristband birth date mismatch during S12.
        ui.bandBirthDate="1999-01-01";
        Tap("读回：身份术式"); Expect(PreopCheck.SignInPage.Item);
        Check(ui.note.text.Contains("X01"),"X01 conflict was not flagged on S12 Item 0");
        Tap("强行读回通过"); Expect(PreopCheck.SignInPage.Item);
        Check(!pre.IsSignInItemValid(0),"Forced readback bypassed X01 conflict");
        Tap("暂停并团队复核"); Expect(PreopCheck.SignInPage.ConflictStop);
        Capture("op-s12-x01",true);
        Tap("请求团队复核纠正"); Expect(PreopCheck.SignInPage.Item);
        Check(ui.bandBirthDate==ui.birthDate && !pre.IsSignInItemValid(0),"Team X01 correction auto-confirmed item without operator readback");
        Tap("向护士读回确认"); Expect(PreopCheck.SignInPage.Menu);
        Check(pre.IsSignInItemValid(0) && ui.note.text.Contains("护士"),"Item 0 identity readback did not confirm");

        // Confirm Item 1 (Site & Mark) and Item 2 (Consent), which auto-switches menu to Tab 1 (Items 4-5).
        Tap("读回：部位标记"); Expect(PreopCheck.SignInPage.Item);
        Tap("请求护士协查"); Expect(PreopCheck.SignInPage.Item);
        Check(!pre.IsSignInItemValid(1),"Nurse assist bypassed operator readback");
        Tap("向护士读回确认"); Expect(PreopCheck.SignInPage.Menu);
        Tap("读回：知情同意"); Expect(PreopCheck.SignInPage.Item);
        Tap("向护士读回确认"); Expect(PreopCheck.SignInPage.Menu);
        Check(pre.signInTab==1 && pre.IsSignInItemValid(1) && pre.IsSignInItemValid(2),"S12 did not advance to Tab 1 after first 3 items");

        // Deliberately skip Item 3 (Allergy & Medication) and confirm ONLY Item 4 (Readiness & Emergency).
        Tap("读回：准备应急"); Expect(PreopCheck.SignInPage.Item);
        Check(ui.description.text.Contains("不机械照搬全麻"),"Local-anesthesia adapted Sign In scope missing");
        Tap("向护士读回确认"); Expect(PreopCheck.SignInPage.Menu);
        Check(pre.ConfirmedValidCount==4 && !pre.IsSignInItemValid(3),"Expected 4/5 items confirmed with Item 3 omitted");

        Tap("完成首次核查"); Expect(PreopCheck.SignInPage.Menu);
        Check(!pre.SignInCompleted && !pre.PreparationAreaUnlocked && ui.note.text.Contains("过敏、用药与既往反应"),
            "Deliberately omitting 1 Sign In item did not report exact missing item: "+ui.note.text);
        Capture("op-s12-missing",true);
        Pass(stage);

        stage="S12 prerequisite revocation invalidates confirmation, and X13 abnormal discomfort pauses main line";
        // Revoke S11 surgical light prerequisite after Item 4 was already confirmed!
        Check(pre.IsSignInItemValid(4),"Item 4 should be confirmed before revocation");
        pre.lightPowerOn=false;
        yield return null;
        Check(!pre.signInConfirmed[4] && !pre.IsSignInItemValid(4) && pre.IsSignInItemValid(0) && pre.IsSignInItemValid(1) && pre.IsSignInItemValid(2),
            "Revoking S11 lamp power did not invalidate Item 4 confirmation while preserving unaffected items");
        Tap("读回：准备应急"); Expect(PreopCheck.SignInPage.Item);
        Tap("跳过异常强行确认"); Expect(PreopCheck.SignInPage.Item);
        Check(!pre.lightPowerOn && !pre.IsSignInItemValid(4),"Revoked prerequisite was bypassed");
        Tap("协助恢复准备条件"); Expect(PreopCheck.SignInPage.Item);
        Check(pre.lightPowerOn && pre.LightingValid,"Nurse readiness recovery did not restore surgical light");
        Tap("向护士读回确认"); Expect(PreopCheck.SignInPage.Menu);
        Check(pre.IsSignInItemValid(4),"Re-confirming restored Item 4 failed");

        // Trigger X13 patient abnormal discomfort -> immediately pauses main Sign In flow!
        pre.patientAbnormalDiscomfort=true;
        yield return null;
        Expect(PreopCheck.SignInPage.DiscomfortStop);
        Capture("op-s12-x13",true);
        Tap("忽略不适继续核查"); Expect(PreopCheck.SignInPage.DiscomfortStop);
        Check(ui.note.text.Contains("X13"),"Ignoring X13 abnormal discomfort was allowed");
        Tap("呼叫指导医师团队"); Expect(PreopCheck.SignInPage.DiscomfortStop);
        Check(ui.description.text.Contains("不涉及自行给药"),"X13 instructor reply missing non-medication boundary");
        Tap("评估平稳，重核准备"); Expect(PreopCheck.SignInPage.Menu);
        Check(!pre.patientAbnormalDiscomfort && !pre.IsSignInItemValid(4),"X13 recovery did not require re-confirming readiness");

        // Fill in omitted Item 3 and re-confirm Item 4 -> all 5 items valid!
        Tap("读回：过敏用药"); Expect(PreopCheck.SignInPage.Item);
        Tap("向护士读回确认"); Expect(PreopCheck.SignInPage.Menu);
        Tap("读回：准备应急"); Expect(PreopCheck.SignInPage.Item);
        Tap("向护士读回确认"); Expect(PreopCheck.SignInPage.Menu);
        Check(pre.AllSignInItemsValid && pre.ConfirmedValidCount==5,"All 5 Sign In items should now be valid");
        Capture("op-s12-all5",true);
        Pass(stage);

        stage="S12 failed save guard, duplicate-click & pause delivery guard, C_PreparationArea unlock and post-unlock revocation";
        elapsed=record.elapsedSeconds; record.elapsedSeconds=-20; prior=record.events.Count;
        Tap("完成首次核查"); Expect(PreopCheck.SignInPage.Menu);
        Check(record.events.Count==prior && !pre.SignInCompleted && !pre.PreparationAreaUnlocked && ui.note.text.Contains("保存失败"),
            "Failed S12 save started nurse delivery or unlocked preparation area");
        record.elapsedSeconds=elapsed;

        // Click the physical submit button twice in rapid succession, then pause mid-delivery to prove pause freezes delivery and never duplicates items.
        var submitBtn=Action(ui,"完成首次核查");
        submitBtn.onClick.Invoke();
        submitBtn.onClick.Invoke();
        Check(pre.signInDelivering && !pre.SignInCompleted && !pre.preparedSupplyPack.activeSelf,"Nurse delivery did not enter staged guard");
        rig.Pause();
        yield return new WaitForSeconds(.48f);
        Check(pre.signInDelivering && !pre.SignInCompleted && !pre.preparedSupplyPack.activeSelf,"Pause did not freeze nurse preparation pack delivery");
        rig.Resume();
        float finishDeadline=Time.realtimeSinceStartup+2.0f;
        while(!pre.SignInCompleted && Time.realtimeSinceStartup<finishDeadline) yield return null;
        Expect(PreopCheck.SignInPage.Finished);
        int packInstances=FindObjectsOfType<Transform>(true).Count(t=>t.name==PreopCheck.SignInPrepPackObjectName);
        Check(pre.SignInCompleted && pre.PreparationAreaUnlocked && pre.preparedSupplyPack.activeSelf && pre.preparationReadyBeacon.activeSelf
            && pre.IssuedPrepPackCount==1 && packInstances==1 && Count("S12","完成")==1,
            "S12 completion/unlock or single-instance pack delivery invalid: issued="+pre.IssuedPrepPackCount+" objs="+packInstances+" done="+Count("S12","完成"));
        Capture("op-s12-done",true);

        // Post-completion check mark deletion ("删除一个核查标记即阻断局麻") must immediately withdraw authorization & lock C_PreparationArea!
        pre.RevokeSignInItem(1,"抽检删除部位标记确认");
        Check(!pre.SignInCompleted && !pre.PreparationAreaUnlocked && !pre.preparedSupplyPack.activeSelf && pre.CurrentSignIn==PreopCheck.SignInPage.Menu,
            "Deleting a confirmed check mark did not withdraw Sign In authorization and lock C_PreparationArea");
        // Re-confirm Item 1 and re-complete -> still strictly 1 pack instance (no duplicate item issued!).
        Tap("读回：部位标记"); Expect(PreopCheck.SignInPage.Item);
        Tap("向护士读回确认"); Expect(PreopCheck.SignInPage.Menu);
        Tap("后两项与提交"); Expect(PreopCheck.SignInPage.Menu);
        yield return PressButton(Action(ui,"完成首次核查"));
        finishDeadline=Time.realtimeSinceStartup+2.0f;
        while(!pre.SignInCompleted && Time.realtimeSinceStartup<finishDeadline) yield return null;
        Expect(PreopCheck.SignInPage.Finished);
        packInstances=FindObjectsOfType<Transform>(true).Count(t=>t.name==PreopCheck.SignInPrepPackObjectName);
        Check(pre.SignInCompleted && pre.PreparationAreaUnlocked && pre.preparedSupplyPack.activeSelf
            && pre.IssuedPrepPackCount==1 && packInstances==1 && ActionLabels(ui).SequenceEqual(new[]{"前往备物台","返回大厅复盘"}),
            "Re-authorizing S12 duplicated prep pack or failed to re-unlock: issued="+pre.IssuedPrepPackCount+" objs="+packInstances);

        var archive=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json")));
        var saved=archive.records.Single(r=>r.id==id);
        Check(saved.status=="进行中" && saved.events.Count(e=>e.step=="S12" && e.kind=="流程")==1
            && saved.events.Any(e=>e.step=="S12" && e.kind=="完成") && !saved.events.Any(e=>e.step=="S13" || e.step=="S59"),"Incorrect S12 checkpoint on disk");
        File.AppendAllText(Work+"/intake.txt","\n--- S12\n"+string.Join("\n",saved.events.Where(e=>e.step=="S12").Select(e=>e.step+" "+e.kind+" "+e.message)));
        Pass(stage);
    }
    void Log(string msg)=>File.AppendAllText(Work+"/prep-debug.txt",msg+"\n");
    // Measure the relaxed fingertip in free space. A palm pressed into the patient gives a false controller offset.
    IEnumerator TouchWithIndex(bool leftHand,Transform site,Vector3 target)
    {
        var hand=leftHand?rig.player.handLeft:rig.player.handRight;
        var controller=leftHand?rig.leftController:rig.rightController;
        var tip=hand.fingers.Single(f=>f.fingerType==FingerEnum.index).tip;
        Pose(leftHand,target+site.up*.28f,site.rotation);
        yield return new WaitForSeconds(.4f);
        Pose(leftHand,target+(controller.position-tip.position),site.rotation);
        yield return new WaitForSeconds(.45f);
    }

    IEnumerator Palm(bool leftHand,Vector3 target)
    {
        var hand=leftHand?rig.player.handLeft:rig.player.handRight;
        var controller=leftHand?rig.leftController:rig.rightController;
        // Approach the pad palm down. Reusing a previous tool rotation can drive the fingers into the bench.
        var toFollow=Quaternion.Inverse(hand.transform.rotation);
        var followToPalm=toFollow*hand.palmTransform.rotation;
        var rotation=Quaternion.LookRotation(Vector3.down,Vector3.forward)*Quaternion.Inverse(followToPalm);
        var delta=rotation*Quaternion.Inverse(hand.follow.rotation);
        var offset=delta*(hand.follow.position-controller.position)+rotation*(toFollow*(hand.palmTransform.position-hand.transform.position));
        Pose(leftHand,target-offset,delta*controller.rotation);
        yield return new WaitForSeconds(.42f);
    }
    IEnumerator GripPrep(Grabbable item)
    {
        CheckReach(item.transform);
        var eye=rig.player.headCamera.transform;
        Pose(false,eye.position+eye.rotation*new Vector3(.18f,-.32f,.32f),eye.rotation);
        yield return new WaitForSeconds(.3f);
        var palm=rig.player.handRight.palmTransform;
        // Move the tracked hand over each real pickup. Keep the item on its physics surface.
        var c=rig.rightController;
        var gap=item.GetComponent<BoxCollider>().size.y*Mathf.Abs(item.transform.lossyScale.y)*.5f+.05f;
        for(int i=0;i<5;i++)
        {
            var delta=Quaternion.FromToRotation(palm.forward,Vector3.down);
            var p=item.transform.position+Vector3.up*(gap+(i==0?.14f:0));
            Pose(false,p+delta*(c.position-palm.position),delta*c.rotation);
            yield return new WaitForSeconds(.12f);
        }
        var hand=rig.player.handRight;
        hand.highlighter.ClearHighlights(); hand.highlighter.UpdateHighlight(true,true);
        Grip(false,true);
        float limit=Time.realtimeSinceStartup+2.5f;
        while(!item.GetHeldBy().Contains(hand) && Time.realtimeSinceStartup<limit) yield return null;
        Check(hand.holdingObj==item && item.IsHeld(),"Grip failed "+item.name+" obj="+item.transform.position+" palm="+palm.position);
    }
    IEnumerator MoveHeld(Grabbable item,Vector3 target,Quaternion rot)
    {
        var c=rig.rightController;
        var origin=item.transform.position;
        var from=item.transform.rotation;
        for(int n=1;n<=16 && item.IsHeld();n++)
        {
            var t=Mathf.Min(1,n/10f);
            var delta=Quaternion.Slerp(from,rot,t)*Quaternion.Inverse(item.transform.rotation);
            Pose(false,Vector3.Lerp(origin,target,t)+delta*(c.position-item.transform.position),delta*c.rotation);
            yield return new WaitForSeconds(.055f);
        }
        Log("Move "+item.name+" to "+target+" actual "+item.transform.position+" held="+item.IsHeld()+" up="+item.transform.up);
    }
    IEnumerator Drop(Grabbable item)
    {
        var eye=rig.player.headCamera.transform;
        var ui=FindObjectOfType<ProcedureIntake>();
        Grip(false,false);
        yield return new WaitForSeconds(.16f);
        Log("Release "+item.name+" @"+item.transform.position+" v="+item.body.velocity);
        Pose(false,eye.position+eye.rotation*new Vector3(.19f,-.26f,.34f),eye.rotation);
        yield return new WaitForSeconds(.38f);
        Log("Settled "+item.transform.position+" "+ui.description.text.Replace("\n"," / "));
    }

    // Keep the same world pose while simulating a user away from the tracking origin.
    void ShiftTrackingOrigin(Vector3 offset)
    {
        var player=rig.player;
        player.trackingContainer.position-=player.trackingContainer.TransformVector(offset);
        head.devicePosition+=offset;
        head.centerEyePosition=head.devicePosition;
        left.devicePosition+=offset;
        right.devicePosition+=offset;
        player.headCamera.transform.localPosition=head.devicePosition;
        rig.leftController.localPosition=left.devicePosition;
        rig.rightController.localPosition=right.devicePosition;
        player.Recenter();
        Queue();
    }

    void CheckGloveModels(ProcedureIntake ui,int contaminated=-1)
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/QuestRig.prefab");
        for(int i=0;i<2;i++)
        {
            var hand=i==0?rig.player.handLeft:rig.player.handRight;
            var skin=hand.transform.Find("Pivot/HAND/Model").GetComponent<SkinnedMeshRenderer>();
            var original=prefab.transform.Find("Camera Offset/"+hand.name+"/Pivot/HAND/Model").GetComponent<SkinnedMeshRenderer>();
            bool worn=ui.preop.IsGloved(i) || contaminated==i;
            Check(skin.enabled && skin.sharedMesh==(worn?ui.gloveMesh:original.sharedMesh)
                && skin.sharedMaterial==(worn?ui.gloveMaterial:original.sharedMaterial),"Incorrect T04 mesh/material "+hand.name);
            var props=new MaterialPropertyBlock();
            skin.GetPropertyBlock(props);
            Check(contaminated==i?props.GetColor("_BaseColor").r>.9f && props.GetColor("_BaseColor").g<.4f:props.isEmpty,
                "Stale or missing contamination tint "+hand.name);
            Check(skin.bones.Length==17 && skin.bones.All(b=>b && b.IsChildOf(hand.transform))
                && skin.bones.Select(b=>b.name).SequenceEqual(original.bones.Select(b=>b.name)),"Hand bones changed "+hand.name);
            var bounds=original.localBounds;
            if(worn) bounds.Expand(.12f);
            Check(skin.localBounds.center==bounds.center && skin.localBounds.extents==bounds.extents,"Hand bounds changed "+hand.name);
        }
    }

    IEnumerator CheckPreparation()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var pre=ui.preop;
        var record=TrainingSession.Current.Record;
        var eye=rig.player.headCamera.transform;
        int Count(string step,string kind)=>record.events.Count(e=>e.step==step && e.kind==kind);
        void Tap(string label)=>Action(ui,label).onClick.Invoke();
        void Expect(PreopCheck.Stage expected)=>Check(pre.CurrentStage==expected && !ui.Busy,
            "Expected "+expected+" got "+pre.CurrentStage+" "+ui.heading.text+" "+ui.note.text);
        stage="S13 entry, flip, reject defective pack, distinct replacement & durable acceptance";
        File.WriteAllText(Work+"/prep-debug.txt","");
        float original=record.elapsedSeconds;
        record.elapsedSeconds=-10;
        Tap("前往备物台"); Expect(PreopCheck.Stage.S12);
        record.elapsedSeconds=original;
        pre.damagedPack=true;
        var offset=new Vector3(1.6f,0f,9.8f);
        var stand=pre.preparationStand;
        var expectedEye=stand.position+Vector3.up*(eye.position.y-rig.player.body.position.y);
        ShiftTrackingOrigin(offset);
        yield return PressButton(Action(ui,"前往备物台"));
        yield return new WaitForSeconds(.95f);
        Expect(PreopCheck.Stage.S13);
        CheckStation(stand,ui.panel.transform);
        Check(Vector3.Distance(eye.localPosition,head.devicePosition)<.1f && Vector3.Distance(eye.position,expectedEye)<.1f,
            "S13 after fade: eye "+eye.position+" body "+rig.player.body.position+" expected "+expectedEye);
        Pass("S12 to S13 with off-center tracking, facing preparation bench after movement resumes");
        Log("C eye "+eye.position+" table "+pre.Package.transform.position+" panel "+ui.panel.transform.position);
        Capture("op-s13",true);
        ShiftTrackingOrigin(-offset);
        Tap("核对并交");Expect(PreopCheck.Stage.S13);
        Tap("退回更换");
        Check(pre.PackSerial==2 && !pre.PackTurned && pre.IssuedPrepPackCount==1,"Replacement not unique");
        Tap("核对并交");Expect(PreopCheck.Stage.S13);
        var pack=pre.Package;
        var packHome=pack.transform.position;
        yield return GripPrep(pack);
        yield return MoveHeld(pack,eye.position+new Vector3(.04f,-.31f,.43f),Quaternion.Euler(180,0,0));
        Check(pre.PackTurned,"No flip detected "+pack.transform.up);
        Tap("核对并交");Expect(PreopCheck.Stage.S13);
        yield return MoveHeld(pack,eye.position+new Vector3(.04f,-.31f,.43f),Quaternion.identity);
        yield return MoveHeld(pack,packHome+Vector3.up*.08f,Quaternion.identity);
        yield return Drop(pack);
        Tap("核对并交"); Expect(PreopCheck.Stage.S14);
        Check(Count("S13","完成")==1 && Count("S13","纠正")==1,"Wrong pack event count");
        Pass(stage);
        stage="S14 cap, mask via AutoHand and explicit hand readiness";
        Tap("确认手部"); Expect(PreopCheck.Stage.S14);
        Capture("op-s14",true);
        foreach(var item in new[]{pre.Cap,pre.Mask})
        {
            yield return GripPrep(item);
            yield return MoveHeld(item,eye.position+new Vector3(.01f,item==pre.Cap?.08f:-.10f,.165f),Quaternion.identity);
            Grip(false,false);yield return new WaitForSeconds(.22f);
            Check(!item.gameObject.activeSelf && !item.IsHeld(),"Wearable not accepted "+item.name+" "+item.transform.position);
        }
        Tap("确认手部"); Expect(PreopCheck.Stage.Gloves);
        Check(pre.CapOn && pre.MaskOn && Count("S14","完成")==1,"Attire incomplete"); Pass(stage);

        stage="S15-S16 same bench, pause and wrong side, independent T04 mesh and material";
        CheckGloveModels(ui);
        var leftPad=pre.GloveTarget(0).position;
        var rightPad=pre.GloveTarget(1).position;
        var rest=eye.position+Vector3.forward*.31f-Vector3.up*.21f;
        yield return Palm(false,rest+Vector3.right*.18f);
        yield return Palm(true,rest-Vector3.right*.18f);
        Capture("op-gloves",true,lookAt:pre.GloveTarget(0));
        yield return Palm(false,leftPad);
        Check(!pre.IsGloved(0) && !pre.IsGloved(1),"Wrong hand accepted");
        rig.Pause(); yield return null;
        yield return Palm(false,rightPad);
        Check(!pre.IsGloved(1),"Pause allowed glove change");
        rig.Resume();yield return new WaitForSeconds(.24f);
        Check(!pre.IsGloved(1),"Paused contact counted on resume");
        yield return Palm(false,rest+Vector3.right*.18f);
        yield return Palm(false,rightPad);
        Check(pre.IsGloved(1) && !pre.IsGloved(0) && !pre.BothGloved && ActionLabels(ui).Length==0,
            "Only right should be gloved "+rig.player.handRight.palmTransform.position+" target "+rightPad);
        CheckGloveModels(ui);
        yield return Palm(false,rest+Vector3.right*.18f);
        yield return Palm(true,leftPad);
        Check(pre.BothGloved && Count("S15","完成")==1 && Count("S16","完成")==1,"Left glove did not finish pair "+rig.player.handLeft.palmTransform.position+" target "+leftPad);
        yield return Palm(true,rest-Vector3.right*.18f);
        CheckGloveModels(ui);
        Capture("op-gloved",true);Pass(stage);

        stage="S17 peripheral contact blocks counting and requires fresh glove without double completion";
        yield return Click(Action(ui,"前往器械台"));
        yield return new WaitForSeconds(.91f);
        Expect(PreopCheck.Stage.S17);
        CheckCart(ui);
        Log("D eye "+eye.position+" slot "+pre.PlacementTarget+" delivery "+pre.CurrentItem.transform.position);
        Check(pre.CurrentItem.transform.position.y>pre.PlacementTarget.y-.013f,"Delivery item sunk below the blue tray");
        Capture("op-s17",true);
        Capture("op-tray",true,lookAt:pre.CurrentItem.transform);
        Tap("提交初次");Check(!pre.CountConfirmed && pre.Counted==0,"Empty tray accepted");
        yield return Palm(false,pre.OutsideZone+Vector3.up*.03f);
        Check(!pre.IsGloved(1) && pre.IsGloved(0) && !pre.CurrentItem.isGrabbable,"Peripheral zone ignored");
        CheckGloveModels(ui,1);
        Capture("op-contaminated",true,lookAt:rig.player.handRight.palmTransform);
        yield return Palm(false,eye.position+new Vector3(.2f,-.22f,.3f));
        yield return Palm(false,pre.GloveTarget(1).position);
        Check(pre.BothGloved && pre.CurrentItem.isGrabbable && Count("S16","完成")==1,"Reglove not restored");
        CheckGloveModels(ui);
        Pass(stage);

        stage="S17 isolated drop, replacement lineage, real grips and unique stable placement";
        var old=pre.CurrentItemId;
        var first=pre.CurrentItem;
        first.body.position=first.transform.position+Vector3.down*.4f;
        yield return new WaitForSeconds(.16f);
        Check(pre.ItemQuarantined && pre.Counted==0,"Drop not quarantined");
        Tap("请护士补发");
        rig.Pause();yield return new WaitForSeconds(.16f);
        var replacement=pre.CurrentItem;
        rig.Resume();yield return new WaitForSeconds(.24f);
        Check(replacement==pre.CurrentItem && pre.Counted==0 && !pre.ItemQuarantined,"Pause changed replacement");
        Check(old!=pre.CurrentItemId && record.events.Any(e=>e.message.Contains(old) && e.message.Contains(pre.CurrentItemId)),"Replacement lost provenance");
        int total=pre.CountTotal;
        Check(total==9,"Unexpected initial count");
        for(int number=0;number<total;number++)
        {
            var tool=pre.CurrentItem;
            string id=pre.CurrentItemId;
            var dest=pre.PlacementTarget;
            Check(Vector3.ProjectOnPlane(dest-eye.position,Vector3.up).magnitude<.72f,"Count slot out of reach: "+dest);
            Log("Grip "+id+" at "+tool.transform.position+" -> "+dest);
            yield return GripPrep(tool);
            if(number==0)
            {
                yield return MoveHeld(tool,dest+new Vector3(.17f,.04f,0),Quaternion.identity);
                yield return Drop(tool);
                Check(pre.Counted==0 && !pre.ItemQuarantined,"Wrong slot accepted");
                Tap("请护士重递");
                Check(id==pre.CurrentItemId,"Re-offer replaced good item");
                yield return GripPrep(tool);
            }
            yield return MoveHeld(tool,dest+Vector3.up*.045f,Quaternion.identity);
            Check(pre.Counted==number,"Held item counted");
            yield return Drop(tool);
            Check(pre.Counted==number+1 && !tool.isGrabbable,"Placement "+id+" failed "+tool.transform.position+
                " target "+dest+" note "+ui.note.text+" header "+ui.heading.text);
            if(number==0)
            {
                var second=pre.CurrentItem;
                pre.RevokeSignInItem(1);
                Check(!pre.PreparationAreaUnlocked && !pre.S19Ready,"Revoked authorization still active");
                Tap("返回床旁核查"); yield return new WaitForSeconds(.95f);
                Expect(PreopCheck.Stage.S12);
                CheckStation(ui.bedsideStand,ui.panel.transform);
                Tap("读回：部位标记"); Tap("向护士读回确认"); Tap("后两项与提交"); Tap("完成首次核查");
                yield return new WaitForSeconds(.55f);
                Tap("继续准备"); yield return new WaitForSeconds(.95f);
                Expect(PreopCheck.Stage.S17);
                CheckCart(ui);
                Check(pre.Counted==1 && pre.CurrentItem==second && pre.BothGloved && !pre.preparedSupplyPack.activeSelf
                    && pre.IssuedPrepPackCount==1,"Recheck lost count state or issued a new pack");
            }
        }
        Check(Count("S17","清点")==total,"Duplicate item");
        Capture("op-counted",true,lookAt:first.transform);
        Tap("提交初次");Check(pre.CountConfirmed && Count("S17","完成")==1,"First count not saved");
        Pass(stage);

        stage="S18 correct product and history, save failure, S19 boundary, same case ID";
        pre.wrongProduct=true;
        Tap("返回床旁");yield return new WaitForSeconds(.95f);
        Expect(PreopCheck.Stage.S18);
        CheckStation(ui.bedsideStand,ui.panel.transform);
        Tap("核对并接收");
        Check(!pre.ProductAccepted && ui.note.text.Contains("无法接收"),"Wrong label accepted");
        Capture("op-s18-mismatch",true);
        Tap("请护士复核");
        original=record.elapsedSeconds;record.elapsedSeconds=-10;
        Tap("核对并接收");Check(!pre.ProductAccepted && ui.note.text.Contains("保存失败"),"Bad save advanced S18");
        record.elapsedSeconds=original;
        yield return PressButton(Action(ui,"核对并接收"));
        Check(pre.S19Ready && Count("S18","完成")==1 && !record.events.Any(e=>e.step=="S19" || e.step=="S59"),"Bad S18 boundary");
        var saved=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json"))).records.Single(r=>r.id==record.id);
        Check(saved.status=="进行中" && saved.events.Count(e=>e.step=="S18" && e.kind=="完成")==1,"Lost S18 checkpoint");
        File.WriteAllLines(Work+"/preparation.txt",saved.events.Where(e=>string.CompareOrdinal(e.step,"S13")>=0).Select(e=>e.step+" "+e.kind+" "+e.message));
        Capture("op-prepared",true);
        Pass(stage);
    }

    IEnumerator CheckOperativeField()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var pre=ui.preop;
        var eye=rig.player.headCamera.transform;
        var site=pre.operationSiteRoot;
        var record=TrainingSession.Current.Record;
        var cfg=ui.field;
        void Tap(string label)=>Action(ui,label).onClick.Invoke();
        int Count(string step,string kind)=>record.events.Count(e=>e.step==step && e.kind==kind);
        void Expect(PreopCheck.Stage s)=>Check(pre.CurrentStage==s && !ui.Busy,
            "Expected "+s+" got "+pre.CurrentStage+" "+ui.heading.text+" "+ui.note.text);
        IEnumerator WaitDemo()
        {
            float remaining=pre.DemoRemaining;
            rig.Pause();
            yield return new WaitForSeconds(.23f);
            Check(Mathf.Abs(remaining-pre.DemoRemaining)<.05f,"Pause advanced "+pre.CurrentStage);
            rig.Resume();
            yield return new WaitForSeconds(remaining+.38f);
        }
        IEnumerator MoveTip(Grabbable tool,Vector3 point,Quaternion rotation,bool syringe=false)
        {
            Vector3 local=syringe?new Vector3(0,-.076f,0):new Vector3(-.104f,0,0);
            yield return MoveHeld(tool,point-rotation*local,rotation);
            Log("Tip "+(syringe?pre.NeedleTip:pre.ForcepsTip)+" target "+point+" "+ui.heading.text+" "+ui.note.text);
        }
        void ConfirmAll()
        {
            Tap("读回身份"); Tap("读回部位"); Tap("读回术式");
            Tap("后两项与提交"); Tap("读回局麻效果"); Tap("读回无菌准备");
        }

        stage="S19 real forceps, no pre-clamp or air progress, two swabs and separate coverage";
        Check(cfg.Valid && !cfg.pooling && !cfg.testPain && !cfg.injectionPain && !cfg.wrongLabel && !cfg.patientDistress,"Default scenario unsafe");
        cfg.dryDemoSeconds=cfg.observeDemoSeconds=1.2f;
        float original=record.elapsedSeconds; record.elapsedSeconds=-10;
        Tap("继续 S19"); Expect(PreopCheck.Stage.S18); record.elapsedSeconds=original;
        yield return PressButton(Action(ui,"继续 S19"));
        yield return new WaitForSeconds(.32f);
        Expect(PreopCheck.Stage.S19);
        Tap("核对覆盖"); Expect(PreopCheck.Stage.S19);
        var tool=pre.Forceps;
        Log("Start S19 tool "+tool.transform.position+" swab "+pre.SwabHome+" tray "+pre.FieldTray+" site "+site.position);
        Capture("op-s19-tray",true,lookAt:tool.transform);
        yield return GripPrep(tool);
        var down=Quaternion.Euler(0,0,90);
        var normal=site.rotation*down;
        yield return MoveTip(tool,pre.SwabHome+Vector3.up*.18f,down);
        Trigger(true); yield return new WaitForSeconds(.18f);
        yield return MoveTip(tool,pre.SwabHome,down);
        Check(!pre.SwabHeld,"Pre-closed jaws acquired swab");
        Trigger(false); yield return new WaitForSeconds(.18f);
        for(int group=0;group<2;group++)
        {
            if(group==1) yield return MoveTip(tool,pre.SwabHome,down);
            Trigger(true); yield return new WaitForSeconds(.18f);
            Check(pre.SwabHeld,"No pinch "+pre.ForcepsTip+" swab "+pre.SwabHome+" "+ui.note.text);
            yield return MoveTip(tool,pre.WipeTarget+site.up*.13f,normal);
            Check(pre.Wiped==group*3,"Air sweep counted");
            for(int j=0;j<3;j++)
            {
                var target=pre.WipeTarget+site.up*.011f;
                yield return MoveTip(tool,target,normal);
                Check(pre.Wiped==group*3+j+1,"Wipe "+j+" failed @"+pre.ForcepsTip+" vs "+target+" "+ui.note.text);
                if(j==1 && group==0) Capture("op-s19-wipe",true,focus:site);
            }
            yield return MoveTip(tool,pre.ForcepsTip+site.up*.14f,normal);
            yield return MoveTip(tool,pre.SwabBin,down);
            Trigger(false); yield return new WaitForSeconds(.16f);
            Check(pre.SwabsReturned==group+1,"No swab return "+pre.ForcepsTip+" vs "+pre.SwabBin);
        }
        yield return MoveHeld(tool,pre.FieldTray+Vector3.up*.092f,Quaternion.identity);
        yield return Drop(tool);
        cfg.pooling=true;
        Tap("核对覆盖"); Expect(PreopCheck.Stage.S20);
        Check(Count("S19","回收")==2 && Count("S19","完成")==1,"Swab counts");
        Pass(stage);

        stage="S20 compressed wait, pause, X05 pooling blocks confirmation";
        Tap("确认干燥"); Expect(PreopCheck.Stage.S20);
        yield return WaitDemo();
        Tap("确认干燥"); Expect(PreopCheck.Stage.S20);
        Capture("op-s20-pool",true);
        Tap("请护士处理"); Tap("确认干燥"); Expect(PreopCheck.Stage.S20);
        yield return new WaitForSeconds(1.45f);
        Check(!cfg.pooling && pre.DemoRemaining==0,"X05 still present");
        Tap("确认干燥");Expect(PreopCheck.Stage.S21); Pass(stage);

        stage="S21 dropped drape, upside-down block, AutoHand single grip, window and preserved ink";
        var cloth=pre.FoldedDrape;
        var priorInk=pre.inkTrail.positionCount;
        yield return new WaitForSeconds(.25f);
        cloth.body.position=cloth.transform.position-Vector3.up*.5f;
        yield return new WaitForSeconds(.18f);
        Check(!cloth.gameObject.activeSelf && !pre.DrapePlaced,"Dropped drape was not isolated");
        Tap("请护士换巾");
        yield return GripPrep(cloth);
        yield return MoveHeld(cloth,pre.DrapeTarget+site.up*.15f,site.rotation*Quaternion.Euler(180,0,0));
        yield return MoveHeld(cloth,pre.DrapeTarget,site.rotation*Quaternion.Euler(180,0,0));
        Check(!pre.DrapePlaced && cloth.IsHeld(),"Inverted fold accepted or lost "+cloth.transform.position);
        yield return MoveHeld(cloth,pre.DrapeTarget+site.up*.13f,site.rotation);
        yield return MoveHeld(cloth,pre.DrapeTarget,site.rotation);
        Grip(false,false);
        yield return new WaitForSeconds(.35f);
        Check(pre.DrapePlaced && !cloth.IsHeld() && pre.ExpandedDrape && pre.ExpandedDrape.IsChildOf(site) &&
            pre.inkTrail.positionCount==priorInk && pre.privacyCoverPlaced,"Drape alignment or earlier cover failed "+ui.heading.text+" "+ui.note.text);
        yield return Palm(false,eye.position+eye.rotation*new Vector3(.23f,-.26f,.32f));
        Capture("op-s21-window",true,lookAt:site);
        Capture("op-s21-opening",true,focus:site);
        cfg.wrongLabel=true;
        Tap("确认术区"); Expect(PreopCheck.Stage.S22);Pass(stage);

        stage="S22 reject mismatched label, three readbacks and no early syringe";
        Tap("读回名称");
        Check(!pre.LabelVerified && !pre.Syringe && Count("S22","异常")==1,"Wrong agent allowed");
        Capture("op-s22-label",true);
        Tap("退回标签"); Tap("读回名称"); Tap("读回浓度"); Tap("读回剂量");
        Check(!pre.Syringe && Count("S22","读回")==3,"Incomplete label check");
        Tap("检查并接收"); Expect(PreopCheck.Stage.S23);
        var syringe=pre.Syringe;
        Check(pre.LabelVerified && record.events.Any(e=>e.step=="S17" && e.message.Contains(syringe.name)),"Lost S17 ID");
        Pass(stage);

        stage="S23 sustained on-target trigger, pause, X02 and X13 assistance";
        yield return GripPrep(syringe);
        var point=pre.TeachingSpot+site.up*.012f;
        yield return MoveTip(syringe,point+site.up*.13f,site.rotation,true);
        Trigger(true); yield return new WaitForSeconds(.35f);
        Check(pre.PushProgress==0,"Air injection advanced");
        Trigger(false);yield return new WaitForSeconds(.14f);
        yield return MoveTip(syringe,point,site.rotation,true);
        string originalBand=ui.bandName;
        ui.bandName="模拟腕带冲突";
        Trigger(true);yield return new WaitForSeconds(.25f);
        Check(pre.PushProgress==0,"Changed wristband did not disable the held syringe");
        Trigger(false);ui.bandName=originalBand;yield return new WaitForSeconds(.18f);
        Trigger(true); yield return new WaitForSeconds(.37f);
        float progress=pre.PushProgress;
        Check(progress>0 && progress<1,"No injection at "+pre.NeedleTip+" vs "+point+" "+ui.note.text);
        rig.Pause();yield return new WaitForSeconds(.27f);
        Check(Mathf.Abs(progress-pre.PushProgress)<.03f,"Pause advanced plunger");
        Trigger(false); Grip(false,false);yield return new WaitForSeconds(.1f);
        rig.Resume(); yield return new WaitForSeconds(.45f);
        Expect(PreopCheck.Stage.S23);
        string oldId=syringe.name;
        Check(!syringe.isGrabbable && ui.heading.text.Contains("X06"),"Released off tray not quarantined "+ui.heading.text);
        cfg.patientDistress=true;yield return new WaitForSeconds(.18f);
        Check(pre.PatientPaused,"Patient distress missed");
        Tap("呼叫指导");Tap("已缓解");
        Check(!syringe.isGrabbable && ui.heading.text.Contains("X06"),"Team assessment reactivated lost needle");
        Tap("请护士协助回收");Expect(PreopCheck.Stage.S22);
        Tap("读回名称");Tap("读回浓度");Tap("读回剂量");Tap("检查并接收");
        Check(syringe.name!=oldId && pre.PushProgress>=progress-.03f,"Replacement lost ID or progress");
        cfg.injectionPain=true;
        yield return GripPrep(syringe);
        yield return MoveTip(syringe,point,site.rotation,true);
        Trigger(true); yield return new WaitForSeconds(.55f);
        Trigger(false); Grip(false,false); yield return new WaitForSeconds(.24f);
        Check(pre.PatientPaused && !pre.S27Ready && pre.PushProgress<1,"Pain failed to interrupt");
        Capture("op-s23-stop",true);
        Tap("呼叫指导");Tap("已缓解");
        yield return GripPrep(syringe);
        yield return MoveTip(syringe,point,site.rotation,true);
        Trigger(true);yield return new WaitForSeconds(.23f);
        Capture("op-s23-syringe",true,lookAt:site);
        yield return new WaitForSeconds(1.5f);
        Trigger(false);yield return new WaitForSeconds(.15f);
        Expect(PreopCheck.Stage.S24);
        Check(syringe.IsHeld() && pre.PushProgress==1 && !pre.SyringeDisposed,"Needle custody failed");
        Pass(stage);

        stage="S24 only release in sharps slot, keep ID and disable pickup";
        var tray=pre.handoffTableRoot.Find("SM_OPR_Tray_01");
        Check(tray && !tray.gameObject.activeSelf,"Tray was not cleared for sharps handoff");
        yield return MoveTip(syringe,point+site.up*.20f,site.rotation,true);
        yield return MoveTip(syringe,pre.ReturnSlot+Vector3.up*.18f,Quaternion.identity,true);
        yield return MoveTip(syringe,pre.ReturnSlot+Vector3.up*.042f,Quaternion.identity,true);
        Check(!pre.SyringeDisposed && syringe.IsHeld(),"Sharps counted while held");
        Capture("op-s24-slot",true,lookAt:syringe.transform);
        yield return Drop(syringe);
        Expect(PreopCheck.Stage.S25);
        Check(pre.SyringeDisposed && tray.gameObject.activeSelf && !syringe.isGrabbable && !syringe.gameObject.activeSelf &&
            record.events.Any(e=>e.step=="S24" && e.message.Contains("锐器入口") && e.message.Contains(syringe.name)),"Sharps count invalid");
        Pass(stage);

        stage="S25 timed observation, actual touch test, patient pain and reassessment";
        Tap("询问患者");Check(!pre.EffectConfirmed,"Wait skipped");
        yield return WaitDemo();
        Tap("询问患者");Check(!pre.EffectConfirmed && !pre.TouchTested,"No touch passed");
        cfg.testPain=true;
        yield return TouchWithIndex(false,site,point+site.up*.018f);
        Check(pre.TouchTested,"Touch not detected "+rig.player.handRight.palmTransform.position+" target "+point+" "+ui.note.text);
        Tap("询问患者"); Check(pre.PatientPaused && !pre.S27Ready,"Pain at testing ignored");
        yield return Palm(false,eye.position+eye.rotation*new Vector3(.22f,-.22f,.35f));
        Tap("呼叫指导");Tap("已缓解");
        Check(!pre.TouchTested && pre.DemoRemaining>0,"Pain recovery skipped retest");
        yield return new WaitForSeconds(pre.DemoRemaining+.25f);
        yield return TouchWithIndex(true,site,point+site.up*.022f);
        Check(pre.TouchTested,"Left touch failed "+rig.player.handLeft.palmTransform.position+" target "+point+" "+ui.note.text);
        yield return Palm(true,eye.position+eye.rotation*new Vector3(-.22f,-.22f,.35f));
        Tap("询问患者");Capture("op-s25-feedback",true);
        Tap("确认效果");Expect(PreopCheck.Stage.S26);Pass(stage);

        stage="S26 missing item, write failure, glove invalidation, repeat Time Out, S27 boundary";
        Tap("后两项与提交");Tap("提交核查");Check(!pre.S27Ready,"Empty checklist passed");
        Tap("返回前三项");ConfirmAll();
        original=record.elapsedSeconds; record.elapsedSeconds=-10;
        Tap("提交核查");Check(!pre.S27Ready,"Failed save unlocked");
        record.elapsedSeconds=original;Tap("提交核查");
        Check(pre.S27Ready,"Time Out not accepted "+ui.heading.text+" "+ui.note.text);
        yield return Palm(false,pre.GloveBoundary+Vector3.up*.038f);
        Check(!pre.S27Ready && !pre.BothGloved,"Peripheral contact did not revoke");
        CheckGloveModels(ui,1);
        yield return Palm(false,eye.position+eye.rotation*new Vector3(.23f,-.18f,.24f));
        yield return Palm(false,pre.GloveTarget(1).position);
        Check(pre.BothGloved && !pre.TimeOutConfirmed,"Replacement skipped fresh Time Out");
        CheckGloveModels(ui);
        yield return Palm(false,eye.position+eye.rotation*new Vector3(.2f,-.25f,.36f));
        ConfirmAll();Tap("提交核查");
        Check(pre.S27Ready && Count("S26","读回")==10 && Count("S24","完成")==1 && Count("S23","完成")==1,"Count or authorization mismatch");
        Capture("op-s26",true);
        var archive=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json")));
        var saved=archive.records.Single(r=>r.id==record.id);
        Check(saved.status=="进行中" && !saved.events.Any(e=>e.step=="S27" || e.step=="S59"),"Wrong case boundary");
        File.WriteAllLines(Work+"/field.txt",saved.events.Where(e=>string.CompareOrdinal(e.step,"S19")>=0).Select(e=>e.step+" "+e.kind+" "+e.message));
        Pass(stage);
    }

    IEnumerator CheckExcision()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var p=ui.preop;
        var cfg=ui.excision;
        var site=p.operationSiteRoot;
        var record=TrainingSession.Current.Record;
        void Tap(string label)=>Action(ui,label).onClick.Invoke();
        void Expect(PreopCheck.Stage step)=>Check(p.CurrentStage==step && !ui.Busy,
            "Expected "+step+" got "+p.CurrentStage+" "+ui.heading.text+" "+ui.note.text+" "+ui.description.text);
        void Verify(bool condition,string message)=>Check(condition,message+" "+p.CurrentStage+" "+ui.heading.text+" "+ui.note.text+" "+ui.description.text);
        Quaternion normal=site.rotation*Quaternion.Euler(0,0,90);
        IEnumerator MovePoint(Vector3 dest,bool tray=false)
        {
            var item=p.ActiveTool;
            bool jaw=item==p.Forceps, knife=item==p.Handle, rinse=p.CurrentStage==PreopCheck.Stage.S38;
            var local=knife?new Vector3(-.085f,0,0):jaw?new Vector3(-.104f,0,0):new Vector3(0,rinse?-.074f:-.028f,0);
            var rot=jaw || knife?(tray?Quaternion.Euler(0,0,90):normal):site.rotation;
            yield return MoveHeld(item,dest-rot*local,rot);
            Log("S5 "+p.CurrentStage+" target "+dest.ToString("F4")+" actual "+
                (knife?p.EdgeTip:jaw?p.ForcepsTip:p.DressingTip).ToString("F4")+" "+ui.heading.text+" "+ui.note.text);
        }
        IEnumerator Home()
        {
            var tool=p.ActiveTool;
            yield return MoveHeld(tool,p.FieldTray+Vector3.up*.094f,Quaternion.identity);
            yield return Drop(tool);
        }
        IEnumerator Touch(bool tray=false)
        {
            int before=p.Contacts;
            yield return MovePoint(p.ContactPoint,tray);
            Verify(p.Contacts==before+1,"Expected one contact at "+before);
        }
        IEnumerator Regrip()
        {
            yield return GripPrep(p.ActiveTool);
            yield return MoveHeld(p.ActiveTool,p.FieldTray+Vector3.up*.27f,Quaternion.identity);
        }
        IEnumerator Snap()
        {
            yield return GripPrep(p.Blade);
            yield return MoveHeld(p.Blade,p.BladeSocket.transform.position+Vector3.up*.12f,Quaternion.identity);
            Verify(!p.LockedBlade && p.Blade.IsHeld(),"Blade snapped before reaching the mount");
            yield return MoveHeld(p.Blade,p.BladeSocket.transform.position,Quaternion.identity);
            Grip(false,false);yield return new WaitForSeconds(.35f);
            Verify(p.LockedBlade && !p.Blade.IsHeld() && !p.HandedOver,"AutoHand assembly missing");
            Verify(Vector3.Distance(p.Blade.transform.position,p.BladeSocket.placedOffset.position)<.001f,"Blade locked off the mount");
            Tap("核对组装");
            Tap("请护士交接");
            Verify(!p.HandedOver,"Tray skipped");
            yield return GripPrep(p.Handle);
            yield return MoveHeld(p.Handle,p.ExchangePoint+Vector3.up*.16f,Quaternion.identity);
            yield return MoveHeld(p.Handle,p.ExchangePoint+Vector3.up*.045f,Quaternion.identity);
            Verify(!p.HandedOver,"Held tool registered");
            yield return Drop(p.Handle);
            Tap("请护士交接");
            yield return new WaitForSeconds(1.2f);
            Verify(p.HandedOver && !p.Handle.IsHeld(),"No receipt");
            Expect(PreopCheck.Stage.S27);
            CheckStation(ui.bedsideStand,ui.panel.transform);
            yield return Regrip();
            Expect(PreopCheck.Stage.S28);
        }

        stage="S27 two IDs, dropped blade isolation, snap, tray, nurse receipt and regrip";
        Check(!cfg.complexCase && !cfg.residual && !cfg.rinse && !cfg.persistentBleeding && !cfg.wrongSpecimenLabel,"Wrong default case");
        float savedTime=record.elapsedSeconds;
        record.elapsedSeconds=-10;
        Tap("继续 S27"); Expect(PreopCheck.Stage.S26);
        record.elapsedSeconds=savedTime;
        Tap("继续 S27");
        yield return new WaitForSeconds(1.25f);
        Expect(PreopCheck.Stage.S27);
        CheckCart(ui);
        CheckReach(p.Handle.transform,p.Blade.transform);
        yield return Palm(true,p.OutsideZone+Vector3.up*.03f);
        Verify(p.Stopped && !p.IsGloved(0) && p.IsGloved(1),"Left glove contamination missed");
        CheckGloveModels(ui,0);
        var rest=rig.player.headCamera.transform.position+new Vector3(-.2f,-.22f,.3f);
        yield return Palm(true,rest);
        yield return Palm(true,p.GloveTarget(0).position);
        Verify(p.BothGloved && p.Stopped,"Replacement skipped S27 review");
        CheckGloveModels(ui);
        yield return Palm(true,rest);
        Tap("求助复核");
        Tap("确认五项");
        Pass("S27 left T04 contamination, replacement and repeated readback");
        Tap("核对组装");
        var priorBlade=p.Blade.name;
        Capture("op-s27-cart",true,lookAt:p.Handle.transform);
        PreparationBench.Put(p.Blade,p.Blade.transform.position+Vector3.down*.37f,Quaternion.identity);
        yield return new WaitForSeconds(.5f);
        Verify(p.Stopped && !p.Blade.gameObject.activeSelf,"Drop not isolated");
        Tap("护士补发");
        yield return new WaitForSeconds(.5f);
        Verify(p.Blade.name!=priorBlade && !p.LockedBlade,"Contaminated blade reused");
        yield return Snap();
        Pass(stage);

        stage="S28 blade only, no air or skipped point, five contacts and parked tool";
        yield return MovePoint(p.ContactPoint+site.up*.13f);
        yield return MovePoint(site.TransformPoint(0,.012f,.022f));
        Verify(p.Contacts==0,"Jump or air contact credited");
        yield return MovePoint(site.TransformPoint(0,.15f,.022f));
        yield return MovePoint(site.TransformPoint(0,.15f,-.022f));
        yield return Touch();
        yield return Home();
        PreparationBench.Put(p.Handle,p.FieldTray+Vector3.down*.34f,Quaternion.identity);
        yield return new WaitForSeconds(.45f);
        Verify(p.Stopped,"No X06 on used tool");
        Tap("护士补发");yield return new WaitForSeconds(1.25f);
        Expect(PreopCheck.Stage.S27);
        CheckCart(ui);
        Verify(!p.HandedOver && !p.LockedBlade,"Replacement still armed");
        yield return Snap();
        Verify(p.Contacts==1,"Blade replacement lost prior contacts");
        for(int i=1;i<5;i++) yield return Touch();
        yield return Home();
        Capture("op-s28",true,focus:site);
        Tap("确认本步");Expect(PreopCheck.Stage.S29);Pass(stage);

        stage="S29 clear view alone insufficient, gauze contact and return";
        Tap("复查并交回"); Expect(PreopCheck.Stage.S29);
        yield return Regrip();
        yield return MovePoint(site.TransformPoint(0,.024f,-.02f));
        Verify(!p.Obscured && p.Bleeding,"Clearing view incorrectly controlled source");
        yield return MovePoint(p.ContactPoint);
        Verify(!p.Bleeding,"Active source");
        yield return Home();Tap("复查并交回");Expect(PreopCheck.Stage.S30);Pass(stage);

        stage="S30 single-handed exposure and preserved S09 history";
        yield return Regrip();yield return Touch();yield return Home();
        Tap("确认本步"); Expect(PreopCheck.Stage.S31);
        var specimen=p.Specimen;
        string id=p.SpecimenId;
        Verify(specimen.gameObject.activeInHierarchy && p.InkPointCount>=5,"Missing exposed stage");
        Capture("op-s30-exposed",true,focus:site);Pass(stage);

        stage="S31 normal tissue rejected, X07 protection and unassisted identification";
        cfg.guides=false;
        yield return Regrip();
        yield return MovePoint(site.TransformPoint(0,.016f,-.048f));
        Verify(p.Contacts==0,"Normal tissue accepted");
        yield return MovePoint(p.ProtectedPoint+site.up*.12f);
        yield return MovePoint(p.ProtectedPoint+site.up*.003f);
        Verify(p.Stopped && p.Contacts==0,"No protection");
        yield return Home();Tap("求助复核");
        yield return Regrip();yield return Touch();yield return Touch();
        cfg.guides=true;
        yield return Home();Tap("确认本步");Expect(PreopCheck.Stage.S32);Pass(stage);

        stage="S32 no air separation, three individual attachments";
        yield return Regrip();
        yield return MovePoint(p.ContactPoint+site.up*.085f);
        Verify(!p.Detached && p.Contacts==0,"Flying tool detached tissue");
        for(int i=0;i<3;i++) yield return Touch();
        yield return Home();Tap("确认本步");Expect(PreopCheck.Stage.S33);Pass(stage);
        stage="S33 final attachment required before removal";
        Tap("确认本步"); Verify(!p.Detached,"Premature removal");
        yield return Regrip();yield return Touch();yield return Home();
        Tap("确认本步");Expect(PreopCheck.Stage.S34);Verify(p.Detached,"Still attached");Pass(stage);

        stage="S34 trigger-armed retrieval, same specimen in E tray";
        yield return Regrip();Trigger(true);yield return new WaitForSeconds(.17f);
        yield return MovePoint(p.ContactPoint);
        Verify(!specimen.IsChildOf(p.Forceps.transform),"Pre-closed forceps acquired sample");
        Trigger(false);yield return new WaitForSeconds(.18f);Trigger(true);yield return new WaitForSeconds(.24f);
        Verify(specimen.IsChildOf(p.Forceps.transform),"Failed to pinch specimen");
        yield return MovePoint(p.FieldTray+Vector3.up*.20f,true);
        Trigger(false);yield return new WaitForSeconds(.18f);
        Verify(p.Stopped && !p.InDish,"Sample released outside tray");
        yield return Home();Tap("求助复核");
        Verify(!p.InDish && specimen==p.Specimen && specimen.gameObject.activeInHierarchy,"Recovery duplicated sample");
        yield return Regrip();yield return MovePoint(p.ContactPoint,true);
        Trigger(true);yield return new WaitForSeconds(.24f);
        Verify(specimen.IsChildOf(p.Forceps.transform),"Failed to retrieve recovered specimen");
        yield return MovePoint(p.ExchangePoint+Vector3.up*.03f,true);
        Verify(!p.InDish,"No release yet");
        Trigger(false);yield return new WaitForSeconds(.24f);
        Verify(p.InDish && specimen==p.Specimen && specimen.name==id,"Lost specimen ID");
        yield return Home();Tap("确认本步");Expect(PreopCheck.Stage.S35);Pass(stage);

        stage="S35 residual review, sample and base checked separately";
        cfg.residual=true;yield return null;yield return null;
        Verify(p.Stopped,"Residual overlooked");Tap("求助复核");
        yield return Regrip();yield return Touch(true);yield return Touch();yield return Home();
        Tap("确认本步");Expect(PreopCheck.Stage.S36);Pass(stage);

        stage="S36 packaging, X09 lock and new readback, persistence failure";
        Tap("读回身份");cfg.wrongSpecimenLabel=true;yield return null;yield return null;
        Verify(p.SpecimenMismatch && !p.SentForReview,"Mismatched label allowed");
        Capture("op-s36-check",true);
        Tap("护士复核标签");Tap("读回身份");Tap("读回部位");Tap("读回标本名称");Tap("读回送检单");
        savedTime=record.elapsedSeconds;record.elapsedSeconds=-10;
        Tap("确认送检");Verify(!p.SentForReview,"Failed save permitted dispatch");record.elapsedSeconds=savedTime;
        Tap("确认送检"); Expect(PreopCheck.Stage.S37);
        Verify(p.SentForReview && specimen==p.Specimen && specimen.name==id && specimen.parent.name.Contains("SpecimenContainer"),"Packaging mismatch");
        Pass(stage);

        stage="S37 remaining active point blocks preparation";
        yield return Regrip();
        yield return MovePoint(p.ContactPoint);
        Verify(p.Bleeding && p.Contacts==1,"Single point allowed closure");
        yield return MovePoint(p.ContactPoint);
        yield return MovePoint(p.ContactPoint);
        Verify(!p.Bleeding && !p.Obscured,"Source or coverage left");
        yield return Home();Tap("复查并交回");Expect(PreopCheck.Stage.S38);Pass(stage);

        stage="S38 case-specific assessment, no early S39 or score";
        cfg.rinse=Environment.GetCommandLineArgs().Contains("-shuqiRinse");
        Tap("检查创腔");
        if(cfg.rinse)
        {
            Tap("确认评估");Verify(!p.S39Ready,"Optional branch skipped");
            yield return Regrip();
            yield return MovePoint(p.ContactPoint+site.up*.012f);
            Verify(!p.Rinsed,"Rinse without trigger");
            Trigger(true);yield return new WaitForSeconds(.55f);
            Trigger(false);yield return new WaitForSeconds(.12f);
            Verify(p.Rinsed,"Trigger did not activate");
            yield return Home();
        }
        else Verify(!p.ActiveTool && !p.Rinsed && !p.S39Ready,"Default case incorrectly required a tool");
        Tap("确认评估");Verify(p.S39Ready,"Missing handoff to S39");
        Verify(record.events.Any(e=>e.step=="S38" && e.message.Contains(cfg.rinse?"冲洗及复查已完成":"冲洗不适用")),"Assessment record");
        Capture("op-s38",true);
        var saved=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json"))).records.Single(r=>r.id==record.id);
        for(int step=27;step<=38;step++) Check(saved.events.Count(e=>e.step=="S"+step && e.kind=="完成")==1,"Wrong completion count S"+step);
        Check(!saved.events.Any(e=>e.step=="S39" || e.step=="S59") && saved.status=="进行中","Crossed batch boundary");
        File.WriteAllLines(Work+"/excision.txt",saved.events.Where(e=>string.CompareOrdinal(e.step,"S27")>=0).Select(e=>e.step+" "+e.kind+" "+e.message));
        Pass(stage);
    }

    IEnumerator CheckClosure()
    {
        var ui=FindObjectOfType<ProcedureIntake>();
        var p=ui.preop;
        var cfg=ui.closure;
        var record=TrainingSession.Current.Record;
        var site=p.operationSiteRoot;
        bool deep=Environment.GetCommandLineArgs().Contains("-shuqiDeep");
        void Tap(string key)=>Action(ui,key).onClick.Invoke();
        void Verify(bool ok,string note)=>Check(ok,note+" "+p.CurrentStage+" "+p.StitchStep+" "+ui.heading.text+" "+ui.description.text+" "+ui.note.text);
        void Expect(PreopCheck.Stage step)=>Verify(!ui.Busy && p.CurrentStage==step,"Expected "+step);
        IEnumerator CountAll(bool final)
        {
            yield return new WaitForSeconds(1.3f);
            Expect(final?PreopCheck.Stage.S47:PreopCheck.Stage.S39);
            CheckCart(ui);
            Verify(p.AuditTotal>=11 && p.AuditIndex==0,"No inherited inventory");
            Verify(!p.bedsideBoard.gameObject.activeSelf,"Bedside title overlaps count panel");
            ui.actions[1].onClick.Invoke();
            Verify(p.AuditIndex==0,"Wrong destination accepted");
            ui.actions[0].onClick.Invoke();
            if(final) cfg.finalCount=CountFault.DuplicateId;
            else cfg.beforeCount=CountFault.MissingGauze;
            yield return new WaitForSeconds(.35f);
            Verify(p.CountBlocked && !p.S48Ready,"Missing or duplicate ID ignored");
            Capture(final?"op-s47-block":"op-s39-block",true);
            if(deep && final)
            {
                cfg.finalCount=CountFault.Unresolved;
                Tap("请护士核查");
                Verify(p.CountBlocked && !p.S48Ready,"Unresolved count bypassed");
                cfg.finalCount=CountFault.None;
            }
            Tap("请护士核查");
            Verify(p.AuditIndex==0 && !p.CountBlocked,"No fresh count");
            if(deep && final)
            {
                cfg.finalCount=CountFault.MissingNeedle;
                yield return new WaitForSeconds(.35f);
                Verify(p.CountBlocked && !p.S48Ready,"Missing needle ignored");
                Tap("请护士核查");
            }
            int total=p.AuditTotal;
            for(int i=0;i<total;i++)
            {
                ui.actions[i%2].onClick.Invoke();
                Verify(p.AuditIndex==i+1,"Readback failed at "+i);
            }
            float elapsed=record.elapsedSeconds;
            record.elapsedSeconds=-10; Tap("共同确认");
            Verify(!p.S48Ready,"Failed count save allowed handoff");
            record.elapsedSeconds=elapsed; Tap("共同确认");
            Verify(p.S48Ready==final,"Wrong count boundary");
        }
        Quaternion down=Quaternion.Euler(0,0,90);
        var normal=site.rotation*Quaternion.Euler(0,0,deep?65:55);
        IEnumerator GripAndLift()
        {
            var item=p.ActiveTool;
            yield return GripPrep(item);
            yield return MoveHeld(item,p.FieldTray+Vector3.up*.26f,Quaternion.identity);
        }
        IEnumerator HolderTo(Vector3 point,Quaternion rot,bool clamped)
        {
            var offset=clamped?-.1018f:-.069f;
            yield return MoveHeld(p.Holder,point-rot*new Vector3(offset,0,0),rot);
            Log("Closure "+p.CurrentStage+" "+p.StitchStep+" target "+point.ToString("F4")+" actual "+
                (clamped?p.SutureTip:p.HolderTip).ToString("F4")+" "+ui.note.text);
        }
        IEnumerator Park()
        {
            var item=p.ActiveTool;
            yield return MoveHeld(item,p.FieldTray+Vector3.up*.087f,Quaternion.identity);
            yield return Drop(item);
        }
        IEnumerator ThreadOne(bool inject)
        {
            int valid=p.SkinDone;
            string pos=p.StitchIndex.ToString();
            Tap("核对并领针");
            yield return new WaitForSeconds(.3f);
            if(inject)
            {
                rig.Pause();yield return new WaitForSeconds(.2f);
                Verify(p.StitchStep==PreopCheck.StitchAction.Pick,"Pause advanced");
                rig.Resume();yield return new WaitForSeconds(.22f);
            }
            yield return GripAndLift();
            if(inject)
            {
                Trigger(true);yield return new WaitForSeconds(.16f);
            }
            yield return HolderTo(p.NeedlePad,down,false);
            Verify(p.StitchStep==PreopCheck.StitchAction.Pick,"Pre-closed clamp acquired needle");
            if(inject) { Trigger(false);yield return new WaitForSeconds(.22f); }
            Trigger(true);yield return new WaitForSeconds(.23f);
            Verify(p.StitchStep==PreopCheck.StitchAction.Entry,"No clamp "+pos);
            yield return HolderTo(p.StitchTarget+site.up*.115f,normal,true);
            Verify(p.StitchStep==PreopCheck.StitchAction.Entry,"Air progress");
            if(inject) Capture("op-s42",true,lookAt:p.Holder.transform);
            for(int j=0;j<9;j++)
            {
                var old=p.StitchStep;
                yield return HolderTo(p.StitchTarget,normal,true);
                Verify(!p.StitchBlocked && p.StitchStep==old+1,"Path step "+old+" failed at "+p.SutureTip);
                if(inject && j==3) Capture("op-s43",focus:site);
            }
            Verify(p.StitchStep==PreopCheck.StitchAction.Recycle && p.SkinDone==valid,"Knot skipped collection");
            yield return HolderTo(p.ReturnSlot+Vector3.up*.055f,down,false);
            Trigger(false);yield return new WaitForSeconds(.25f);
            Verify(p.StitchStep==PreopCheck.StitchAction.Park && p.ReturnedCount==p.NeedleCount,"Needle not returned");
            yield return Park();
            Tap("换剪刀");yield return new WaitForSeconds(.3f);
            yield return GripAndLift();
            var angle=site.rotation*Quaternion.Euler(0,0,52);
            var offset=p.ShearsPivot.localPosition+new Vector3(-.062f,.0014f,.000046f);
            if(inject)
            {
                Trigger(true);yield return new WaitForSeconds(.22f);
            }
            yield return MoveHeld(p.Scissors,p.CutTarget-angle*offset,angle);
            Verify(p.StitchStep==PreopCheck.StitchAction.Cut,"Closed scissors credited");
            Trigger(false);yield return new WaitForSeconds(.24f);
            Log("Cut mark "+p.ShearsPivot.InverseTransformPoint(p.CutTarget).ToString("F4"));
            if(inject) Capture("op-s44",focus:site);
            Trigger(true);yield return new WaitForSeconds(.28f);
            Verify(p.StitchStep==PreopCheck.StitchAction.Done,"No snip at "+p.ShearsPivot.InverseTransformPoint(p.CutTarget));
            Trigger(false);yield return Park();
            Tap("复核本针");
        }

        stage="S39 count, individual IDs, X10 missing gauze and save guard";
        Verify(!cfg.deepLayer && cfg.Valid && p.S39Ready,"Invalid closure defaults");
        cfg.deepLayer=deep;
        Tap("继续 S39");yield return CountAll(false);Pass(stage);
        stage="S40 route and material mismatch blocked";
        Tap("继续 S40");yield return new WaitForSeconds(1.3f);
        Expect(PreopCheck.Stage.S40);
        CheckStation(ui.bedsideStand,ui.panel.transform);
        Tap(deep?"仅表层":"深层");Expect(PreopCheck.Stage.S40);
        Tap(deep?"深层":"仅表层");
        Tap(deep?"示教线 A":"示教线 B");Expect(PreopCheck.Stage.S40);
        Tap(deep?"示教线 B":"示教线 A");Pass(stage);

        stage=deep?"S41 independent deep demo with collection":"S41 not applicable with reason";
        if(deep)
        {
            Expect(PreopCheck.Stage.S41);
            yield return ThreadOne(false);
            Verify(p.DeepDone && p.SkinDone==0,"Deep counted as skin");
        }
        else Verify(record.events.Any(e=>e.step=="S41" && e.kind=="不适用"),"No skip reason");
        Expect(PreopCheck.Stage.S42);Pass(stage);

        stage="S42-S44 clamp, ordered path, knot, sharps and real blade crossing";
        yield return ThreadOne(true);
        Verify(p.SkinDone==1 && p.StitchIndex==1,"First stitch did not persist");Pass(stage);
        stage="S45 three distinct skin rows, no skipped stitch";
        yield return ThreadOne(false);
        Verify(p.SkinDone==2 && p.StitchIndex==2,"Third stitch skipped");
        if(deep) cfg.edgeFault=EdgeFault.Tight;
        else cfg.edgeFault=EdgeFault.Gap;
        yield return ThreadOne(false);
        Expect(PreopCheck.Stage.S46);Verify(p.SkinDone==3,"Loop missing");Pass(stage);
        stage="S46 X11 rework only row two and verify margins";
        Capture("op-s46-fault",true,focus:site);
        Tap("检查1");Tap("最终清点");Expect(PreopCheck.Stage.S46);
        Tap("检查2");
        Verify(p.SkinDone==2 && p.StitchIndex==1,"Rework changed adjacent stitches");
        yield return ThreadOne(false);
        Expect(PreopCheck.Stage.S46);
        Tap("检查1");Tap("检查2");Tap("检查3");
        Capture("op-s46",true,focus:site);Pass(stage);
        stage="S47 final individual reconciliation incl. replacement and discarded needles";
        Tap("最终清点");yield return CountAll(true);
        Verify(p.NeedleCount==(deep?5:4) && p.ReturnedCount==p.NeedleCount,"Number of collected needles");
        var saved=JsonUtility.FromJson<TrainingArchive>(File.ReadAllText(Path.Combine(HallRecords.SaveDirectory,"sessions.json"))).records.Single(r=>r.id==record.id);
        Verify(!saved.events.Any(e=>e.step=="S48" || e.step=="S59") && saved.status=="进行中","Unexpected completion");
        var needles=saved.events.Where(e=>e.kind=="锐器回收").Select(e=>e.message.Split(' ').Last()).ToList();
        var snapshot=saved.events.Single(e=>e.step=="S47" && e.kind=="完成");
        Verify(needles.Distinct().Count()==p.NeedleCount && needles.All(id=>snapshot.message.Contains(id+"=锐器盒")),"Duplicate/missing needle");
        File.WriteAllLines(Work+"/closure.txt",saved.events.Where(e=>string.CompareOrdinal(e.step,"S39")>=0).Select(e=>e.step+" "+e.kind+" "+e.message));
        Capture("op-s47",true);Pass(stage);
    }

    IEnumerator CheckConsentRefusal()
    {
        stage="S08 patient refusal safely stops progression, preserves reason and returns";
        hall.ShowHome(); hall.StartSurgery();
        float deadline=Time.realtimeSinceStartup+12f;
        while(SceneManager.GetActiveScene().name!="小手术操作室" && Time.realtimeSinceStartup<deadline) yield return null;
        Check(SceneManager.GetActiveScene().name=="小手术操作室","Refusal test scene load timeout");
        yield return FindRig();
        var ui=FindObjectOfType<ProcedureIntake>();
        var pre=ui.preop;
        yield return new WaitForSeconds(.45f);
        void Tap(string label)=>Action(ui,label).onClick.Invoke();
        // Fast-forward S05 -> S06 -> S07 cleanly into S08.
        Tap("查看手术计划"); Tap("选择本例目标"); Tap("切除上背部肿物"); Tap("前往床旁");
        yield return new WaitForSeconds(.95f);
        Tap("请说出姓名和生日"); Tap("读取患者腕带");
        for(int i=0;i<4;i++) Tap("信息一致");
        Tap("读回并请护士确认"); Tap("继续 S07");
        Tap("询问：过敏史"); Tap("无异常，记录");
        Tap("询问：用药史"); Tap("无异常，记录");
        Tap("询问：既往史"); Tap("无异常，记录");
        Tap("完成问询"); Tap("继续 S08");
        pre.patientRefuses=true;
        Tap("说明：过程答疑"); Tap("说明清醒局麻与伤口");
        Tap("核对：同意记录"); Tap("核对记录条款"); Tap("确认同意记录有效");
        Tap("询问：患者意愿");
        Check(pre.CurrentConsent==PreopCheck.ConsentPage.Willingness,"Did not reach refusal willingness page");
        Capture("op-s08-refuse-choice",true);
        Tap("仍按已签字继续手术");
        Check(pre.CurrentConsent==PreopCheck.ConsentPage.Willingness && !pre.ConsentCompleted && ui.note.text.Contains("撤回同意"),"Forced surgery past patient refusal");
        yield return PressButton(Action(ui,"尊重意愿，停止手术"));
        Check(pre.CurrentConsent==PreopCheck.ConsentPage.Refused && pre.ConsentRefused && !pre.ConsentCompleted,"Did not enter S08 Refused safe-stop page");
        Check(ActionLabels(ui).SequenceEqual(new[]{"返回大厅复盘"}),"Refused page offered forward progression: "+string.Join(",",ActionLabels(ui)));
        Capture("op-s08-refused",true);
        var record=TrainingSession.Current.Record;
        Check(record.events.Count(e=>e.step=="S08" && e.kind=="中止")==1 && !record.events.Any(e=>e.step=="S08" && e.kind=="完成"),"Refusal stop event or completion flag wrong");
        File.AppendAllText(Work+"/intake.txt","\n--- S08 Refusal\n"+string.Join("\n",record.events.Where(e=>e.step=="S08").Select(e=>e.step+" "+e.kind+" "+e.message)));
        yield return PressButton(Action(ui,"返回大厅复盘"));
        deadline=Time.realtimeSinceStartup+12f;
        while(SceneManager.GetActiveScene().name!="学习大厅" && Time.realtimeSinceStartup<deadline) yield return null;
        Check(SceneManager.GetActiveScene().name=="学习大厅","Refusal return to hall timed out");
        yield return FindRig();
        yield return CheckArrivalInput("S08 -> hall");
        yield return Click(Button("ReviewTab0"));
        var last=HallRecords.Records.Last();
        Check(!TrainingSession.Current && hall.detailPage.activeSelf && last.status=="未完成（返回大厅）"
            && hall.detailText.text.Contains("拒绝继续手术") && !last.events.Any(e=>e.step=="S08" && e.kind=="完成"),"Refusal reason missing or marked complete in review");
        Pass(stage);
    }
    IEnumerator Start()
    {
        Check(HallRecords.SaveDirectory==Work+Path.DirectorySeparatorChar+"TestRecords","Tests must have a dedicated save directory");
        HallRecords.Load(); oldProgress=JsonUtility.FromJson<HallProgress>(JsonUtility.ToJson(HallRecords.Progress)); oldRecords=new List<TrainingRecord>(HallRecords.Records);
        if(Application.isBatchMode)
        {
            oldInputSettings=InputSystem.settings;
            var settings=Instantiate(oldInputSettings);
            settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings=settings;
        }
        // Seed poses after the editor has finished its initial XR device reset.
        yield return null;
        // Deactivate the scene simulator before registering layouts so it removes its own devices.
        foreach(var simulator in FindObjectsOfType<XRDeviceSimulator>())
        {
            Check(!simulator.removeOtherHMDDevices,"The simulator would remove a connected headset");
            simulator.gameObject.SetActive(false);
        }
        if(InputSystem.LoadLayout(nameof(XRSimulatedHMD))==null) InputSystem.RegisterLayout<XRSimulatedHMD>();
        if(InputSystem.LoadLayout(nameof(XRSimulatedController))==null) InputSystem.RegisterLayout<XRSimulatedController>();
        headDevice=InputSystem.AddDevice<XRSimulatedHMD>(); leftDevice=InputSystem.AddDevice<XRSimulatedController>(); rightDevice=InputSystem.AddDevice<XRSimulatedController>();
        InputSystem.SetDeviceUsage(leftDevice,UnityEngine.InputSystem.CommonUsages.LeftHand); InputSystem.SetDeviceUsage(rightDevice,UnityEngine.InputSystem.CommonUsages.RightHand);
        int freeAssembly=HallRecords.Progress.assembly.attempts,freeTransfer=HallRecords.Progress.transfer.attempts,freeCut=HallRecords.Progress.cutting.attempts;
        File.WriteAllText(Work+"/grab-pointer-result.txt","");
        yield return FindRig();
        Check(!HallRecords.Progress.leftHanded && HallRecords.Progress.benchOffset==0f &&
            rig.pointer.finger.hand==rig.player.handRight && !rig.player.handRight.left,
            "Startup must use right UI hand and 0 cm even with saved comfort settings");
        Pass("Fresh play uses right UI hand and zero bench offset");
        yield return CheckHallStations();
        if(File.ReadAllText(Marker).Trim()=="procedure")
        {
            bool independent=Environment.GetCommandLineArgs().Contains("-shuqiIndependent");
            stage="S04 start "+(independent?"independent":"guided")+" session from hall";
            hall.ShowHome();
            if(independent) hall.SelectMode("自主练习");
            yield return Click(Button("StartSurgery"));
            Check(TrainingSession.Current,"Hall did not start");
            float deadline=Time.realtimeSinceStartup+12f;
            while(SceneManager.GetActiveScene().name!="小手术操作室" && Time.realtimeSinceStartup<deadline) yield return null;
            Check(SceneManager.GetActiveScene().name=="小手术操作室","Procedure scene load timeout");
            yield return FindRig();
            Check(TrainingSession.Current && TrainingSession.Current.Record.mode==(independent?"自主练习":"引导学习"),"Start button did not transfer session");
            Pass(stage);
            yield return CheckIntake();
            yield return CheckHistory();
            yield return CheckConsent();
            yield return CheckSiteMarking();
            yield return CheckPositioning();
            yield return CheckWorkspace();
            yield return CheckSignIn();
            yield return CheckPreparation();
            yield return CheckOperativeField();
            yield return CheckExcision();
            yield return CheckClosure();
            var caseId=TrainingSession.Current.Record.id;
            yield return CheckPost();
            stage="S59 complete case review in hall";
            deadline=Time.realtimeSinceStartup+12f;
            while(SceneManager.GetActiveScene().name!="学习大厅" && Time.realtimeSinceStartup<deadline) yield return null;
            Check(SceneManager.GetActiveScene().name=="学习大厅","Return to hall timed out");
            yield return FindRig();
            CheckStation(hall.spawn,hall.uiRoot);
            yield return CheckArrivalInput("S59 -> S60");
            var blocks=hall.detailText.GetComponentsInChildren<Text>();
            var review=string.Concat(blocks.Select(b=>b.text));
            Check(!TrainingSession.Current && hall.detailPage.activeSelf && HallRecords.Records.Last().status=="已完成"
                && HallRecords.Records.Last().id==caseId
                && review.Contains("背部示教标记") && review.Contains("离室交接")
                && review.Contains("已完成麻醉前首次团队核查（Sign In）") && review.Contains("已比对 S07")
                && review.Contains("切开前团队暂停") && review.Contains("创腔评估已确认")
                && review.Contains("最终清点一致"),"Review lost procedure steps");
            Check(blocks.Length>1 && blocks.All(b=>b.text.Length<=4000),"Long review mesh not split");
            Button("ScrollDown").onClick.Invoke();
            yield return null;
            float offset=hall.detailScroll.content.anchoredPosition.y;
            Check(offset>0 && offset<hall.detailScroll.viewport.rect.height,"Scroll skipped events");
            Button("ScrollUp").onClick.Invoke();
            Capture("op-review",true); Pass(stage);
            yield return ReviewChecks();
            yield return CheckConsentRefusal();
            FinishTests();
            yield break;
        }
        Capture("home"); hall.ShowCase(); Capture("case"); hall.ShowCalibration(); Capture("calibration"); hall.ShowHome();
        stage="full panel hover, blank click and off-panel hide";
        yield return CheckPanelRay(); Pass(stage);
        stage="UI mode selection";
        yield return Click(Button("ModeIndependent")); Check(hall.Mode=="自主练习","UI click did not select mode");
        yield return Click(Button("ModeGuided")); Check(hall.Mode=="引导学习","Mode mutual exclusion failed"); Pass(stage);
        Capture("grab-pointer-right",true);
        stage="UI cancellation";
        yield return Aim(Button("OpenCase")); Trigger(true); yield return new WaitForSeconds(.1f); rig.Pause();
        Trigger(false); yield return new WaitForSeconds(.15f); Check(hall.homePage.activeSelf,"Canceling a UI press triggered its click");
        rig.Resume(); yield return new WaitForSeconds(.25f); Check(!HallRigUI.GameplayPaused,"Pause did not recover after neutral input"); Pass(stage);
        stage="tracking loss release guard";
        right.isTracked=false; Queue(); yield return new WaitForSeconds(.1f); Check(HallRigUI.GameplayPaused,"Tracking loss did not pause");
        right.isTracked=true; right.grip=1; Queue(); yield return new WaitForSeconds(.1f); Check(HallRigUI.GameplayPaused,"Tracking recovery bypassed neutral grip guard");
        right.grip=0; Queue(); yield return new WaitForSeconds(.2f); Check(!HallRigUI.GameplayPaused,"Neutral tracking recovery failed"); Pass(stage);
        stage="teleport cancel and rearm";
        right=right.WithButton(ControllerButton.Primary2DAxisClick,true); Queue(); yield return new WaitForSeconds(.15f);
        Check(rig.teleporter.line.enabled && !rig.pointer.enabled,"Teleport did not take priority over UI");
        rig.Pause(); yield return new WaitForSeconds(.1f); right=right.WithButton(ControllerButton.Primary2DAxisClick,false); Queue();
        yield return new WaitForSeconds(.1f); Check(!rig.teleporter.line.enabled,"Pause left teleport aiming active");
        rig.Resume(); yield return new WaitForSeconds(.2f);
        right=right.WithButton(ControllerButton.Primary2DAxisClick,true); Queue(); yield return new WaitForSeconds(.15f);
        Check(rig.teleporter.line.enabled,"Teleport could not restart after pause");
        rig.teleporter.CancelTeleport(); right=right.WithButton(ControllerButton.Primary2DAxisClick,false); Queue(); yield return new WaitForSeconds(.15f); Pass(stage);
        stage="left hand TEST GrabPointer pose and click"; hall.SetHandedness(true); yield return new WaitForSeconds(.1f);
        yield return Click(Button("ModeIndependent"),true); Check(hall.Mode=="自主练习","Left hand click failed"); Capture("grab-pointer-left",true);
        hall.SetHandedness(false); yield return new WaitForSeconds(.1f); yield return Click(Button("ModeGuided")); Pass(stage);
        stage="tool near grabs and follow";
        foreach(var tool in hall.tools)
        {
            yield return GrabTool(tool,false);
            Vector3 before=tool.transform.position; Pose(false,rig.rightController.position+new Vector3(.12f,.08f,0),rig.rightController.rotation); yield return new WaitForSeconds(.35f);
            Check(Vector3.Distance(before,tool.transform.position)>.04f,"Held tool did not follow");
            Grip(false,false); yield return new WaitForSeconds(.15f); Check(!tool.Grab.IsHeld(),"Release failed"); tool.GetComponent<Rigidbody>().useGravity=true; tool.ResetTool();
        }
        Pass(stage);
        stage="AutoHand analog forceps and scissors, trigger and grip release";
        File.WriteAllText(Work+"/jaws-result.txt","");
        yield return CheckJaws(hall.tools[1],true); yield return CheckJaws(hall.tools[2],false); Pass(stage);
        stage="Free operations leave drill counts unchanged";
        Check(freeAssembly==HallRecords.Progress.assembly.attempts && freeTransfer==HallRecords.Progress.transfer.attempts && freeCut==HallRecords.Progress.cutting.attempts,"Free play changed counts");
        Check(!hall.drills.Running && !hall.drills.cottonStation.gameObject.activeSelf && !hall.drills.cutStation.gameObject.activeSelf,"Drills started without explicit input");
        Pass(stage);
        yield return CheckDrills();
        Pose(false,new Vector3(.29f,1.26f,.36f),Quaternion.identity);
        Pose(true,new Vector3(-.29f,1.26f,.36f),Quaternion.identity);
        yield return new WaitForSeconds(.4f);
        stage="held tool pause and release recovery";
        var pauseTool=hall.tools[0]; yield return GrabTool(pauseTool,false);
        rig.Pause(); yield return new WaitForSeconds(.1f); Grip(false,false); yield return new WaitForSeconds(.1f);
        rig.Resume(); yield return new WaitForSeconds(.3f);
        Check(!pauseTool.Grab.IsHeld() && !rig.player.handRight.holdingObj,"Released grip stayed held after pause");
        yield return GrabTool(pauseTool,false); Grip(false,false); yield return new WaitForSeconds(.2f);
        pauseTool.GetComponent<Rigidbody>().useGravity=true; pauseTool.ResetTool(); Pass(stage);
        stage="practice sequence and duplicate counting"; hall.ShowPractice();
        int attempts=HallRecords.Progress.attempts, completions=HallRecords.Progress.completions;
        hall.StartPractice(); hall.StartPractice(); Check(HallRecords.Progress.attempts==attempts+1,"Repeated start counted twice");
        Capture("practice");
        var training=hall.PracticeTool; yield return GrabTool(training,false);
        float height=HallRecords.Progress.benchOffset, heightDelta=height>.2f?-.025f:.025f; hall.AdjustBench(heightDelta); Check(HallRecords.Progress.benchOffset==height,"Bench moved a held tool");
        Grip(false,false); yield return new WaitForSeconds(.2f);
        yield return GrabTool(training,true); Check(!training.HandedThisAttempt,"Dropping and later picking up counted as a handover");
        Grip(true,false); yield return new WaitForSeconds(.2f);
        yield return GrabTool(training,false);
        var delta=hall.rotationTarget.rotation*Quaternion.Inverse(training.transform.rotation);
        Pose(false,rig.rightController.position,delta*rig.rightController.rotation); yield return new WaitForSeconds(.8f);
        File.WriteAllText(Work+"/rotation-state.txt","rotation="+training.transform.eulerAngles+" target="+hall.rotationTarget.eulerAngles+" delta="+Quaternion.Angle(training.transform.rotation,hall.rotationTarget.rotation));
        Check(training.RotatedThisAttempt,"Rotation target was not recognized");
        yield return GrabTool(training,true,false); Check(training.HandedThisAttempt,"Single-handed tool did not swap hands");
        Trigger(true); yield return new WaitForSeconds(.2f);
        Check(TipWidth(training)>.014f,"Previous hand still drives the jaws after handover");
        Trigger(false); Trigger(true,true); yield return new WaitForSeconds(.2f);
        Check(TipWidth(training)<.006f,"New hand cannot operate the jaws after handover");
        Trigger(false,true); yield return new WaitForSeconds(.15f);
        Grip(false,false); Grip(true,false); yield return new WaitForSeconds(.2f);
        var body=training.GetComponent<Rigidbody>(); body.useGravity=true; body.position=training.home.position; body.rotation=training.home.rotation; body.velocity=body.angularVelocity=Vector3.zero; Physics.SyncTransforms();
        yield return new WaitForSeconds(1.2f);
        Check(HallRecords.Progress.completions==completions+1,"Released matching tool did not complete practice");
        hall.NotifyPlaced(training); Check(HallRecords.Progress.completions==completions+1,"Placement completion counted twice");
        hall.ResetTools(); Check(HallRecords.Progress.attempts==attempts+1,"Reset modified attempt count"); Pass(stage);
        stage="height and reset"; hall.AdjustBench(heightDelta); Check(Mathf.Abs(HallRecords.Progress.benchOffset-height-heightDelta)<.0001f,"Unheld bench adjustment failed"); hall.AdjustBench(-heightDelta);
        training.transform.position=new Vector3(4,-1,0); body.position=training.transform.position; yield return new WaitForSeconds(.1f); Check(training.transform.position.x<3,"Out-of-bounds tool was not restored"); Pass(stage);
        stage="persistence validation";
        Check(HallRecords.SaveAll(),"Save failed: "+HallRecords.LastError); var progressFile=Path.Combine(HallRecords.SaveDirectory,"hall.json");
        Check(JsonUtility.FromJson<HallProgress>(File.ReadAllText(progressFile)).attempts==attempts+1,"Persisted count mismatch");
        int good=HallRecords.Progress.attempts; HallRecords.Progress.attempts=-1; Check(!HallRecords.SaveProgress(),"Invalid counts were saved"); HallRecords.Progress.attempts=good; Check(HallRecords.SaveProgress(),"Valid save retry failed"); Pass(stage);
        stage="direct surgery start and session transfer";
        hall.ShowHome(); hall.SelectMode("自主练习"); int records=HallRecords.Records.Count;
        hall.StartSurgery(); hall.StartSurgery(); Check(HallRecords.Records.Count==records+1,"Double start created duplicate sessions");
        while(SceneManager.GetActiveScene().name!="小手术操作室") yield return null;
        yield return FindRig(); Check(TrainingSession.Current && TrainingSession.Current.Record.mode=="自主练习" && TrainingSession.Current.Record.caseId=="CASE01","Mode/case did not transfer"); Pass(stage);
        yield return CheckIntake();
        stage="failed save retains active session";
        int savedAttempts=HallRecords.Progress.attempts; HallRecords.Progress.attempts=-1;
        rig.Pause(); TrainingSession.Current.ReturnToHall(); yield return new WaitForSeconds(.6f);
        Check(SceneManager.GetActiveScene().name=="小手术操作室" && !TrainingSession.Current.IsLoading && TrainingSession.Current.Record.status=="进行中","Failed save changed scene or ended session");
        Check(!string.IsNullOrEmpty(TrainingSession.Current.LoadingError) && rig.pauseStatus.text.Contains("保存失败"),"Failed save was not shown in pause UI");
        HallRecords.Progress.attempts=savedAttempts; Pass(stage);
        stage="S06 only: return button leaves S07 unstarted";
        TrainingSession.Current.AddEvent("S05","自动验证：真实事件接口检查","验证");
        rig.Resume(); yield return new WaitForSeconds(.3f);
        Check(!HallRigUI.GameplayPaused,"Could not resume before returning");
        var intakeUi=FindObjectOfType<ProcedureIntake>();
        Check(intakeUi.Current==ProcedureIntake.Page.Finished && !intakeUi.preop.Active,"S06 result page lost before return");
        yield return PressButton(Action(intakeUi,"返回大厅复盘"));
        while(SceneManager.GetActiveScene().name!="学习大厅") yield return null;
        yield return FindRig(); yield return new WaitForSeconds(.2f);
        Check(!TrainingSession.Current && hall.detailPage.activeSelf,"Return did not show review");
        Check(HallRecords.Records.Last().status=="未完成（返回大厅）","Incomplete run was reported as complete");
        Check(!HallRecords.Records.Last().events.Any(e=>e.step=="S07"),"Returning from S06 wrote S07");
        Check(hall.detailText.text.Contains("真实事件接口检查"),"Review did not display actual event"); Pass(stage);
        Capture("review");
        stage="direct followup scene cannot grant credit without handoff";
        var complete=TrainingSession.Begin("引导学习");
        Check(!complete.Complete() && !complete.LoadFollowup(),"Empty session was accepted");
        yield return SceneManager.LoadSceneAsync("复诊室");
        yield return FindRig();
        yield return new WaitForSeconds(.7f);
        var preview=FindObjectOfType<FollowupVisit>();
        Check(preview && !complete.Complete() && !complete.Record.events.Any(e=>e.step=="S59"),"Preview granted credit");
        yield return PressButton(preview.transform.Find("FollowupBriefingPanel_LayoutPlaceholder/FollowupCanvas/ActionCard_0").GetComponent<Button>());
        while(SceneManager.GetActiveScene().name!="学习大厅") yield return null;
        yield return FindRig(); yield return new WaitForSeconds(.2f); Check(HallRecords.Records.Last().status=="未完成（返回大厅）","Missing incomplete status"); Pass(stage);
        FinishTests();
    }
    void FinishTests()
    {
        Restore(); hall.ResetTools(); hall.ShowHome();
        var errorsToKeep=errors.Where(e=>!e.Contains("XRManagerSettings.StopSubsystems called without an initialized manager")).ToArray();
        Check(errorsToKeep.Length==0,"Runtime logged errors: "+string.Join(" | ",errorsToKeep));
        finished=true;
        File.WriteAllText(Work+"/runtime-result.txt","PASS "+passed.Count+" checks\n"+string.Join("\n",passed));
        if(File.Exists(Marker)) File.Delete(Marker);
        EditorApplication.delayCall+=()=>EditorApplication.isPlaying=false;
    }
    void Restore()
    {
        // The batch-only settings clone is destroyed on play-mode exit. Give the
        // Input System its original object back before it restores editor state.
        if(oldInputSettings)
        {
            InputSystem.settings=oldInputSettings;
            oldInputSettings=null;
        }
        if(oldProgress==null) return;
        typeof(HallRecords).GetProperty("Progress").SetValue(null,oldProgress);
        HallRecords.Records.Clear(); HallRecords.Records.AddRange(oldRecords);
        HallRecords.SaveAll(); oldProgress=null;
    }
    void OnDestroy()
    {
        Application.logMessageReceived-=OnLog;
        Restore();
        foreach(var device in new InputDevice[]{leftDevice,rightDevice,headDevice}) if(device!=null && device.added) InputSystem.RemoveDevice(device);
        if(!finished && File.Exists(Marker)) File.Delete(Marker);
    }
}
#endif
