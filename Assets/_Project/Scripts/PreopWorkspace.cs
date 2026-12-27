using System;
using System.Collections.Generic;
using System.Linq;
using Autohand;
using UnityEngine;

namespace ShuQi.VR
{
    // S11 调整照明与工作区（作为 PreopCheck 的分部实现）。
    // 1. SM_OPR_Surgical_Light_01 增加可抓灯柄与实时聚光灯/光斑反馈，拦截关灯与光路遮挡；
    // 2. SM_OPR_Bed_02 升降联动 PatientReferenceRoot（患者、腕带、标记、双支撑与下身盖布同步零漂移），持物时锁定；
    // 3. 校准并检查左侧器械台与右侧交接盘双手可达性，明确无菌操作区与外围物品接触边界。
    public sealed partial class PreopCheck
    {
        public enum WorkspacePage { Adjust, Zones, Finished }
        public WorkspacePage CurrentWorkspace { get; private set; }
        public bool WorkspaceCompleted { get; private set; }

        [Header("S11 照明、台高与工作区（可由菜单预配置或运行时自动装配）")]
        public Transform surgicalBed;
        public Transform bedFootprint;
        public Transform lightHeadPivot;
        public Transform lightHandleSocket;
        public Grabbable lightHandle;
        public Light surgicalSpotLight;
        public Transform lightSpotDisc;
        public Transform instrumentCartRoot, handoffTableRoot;
        public Transform instrumentReachTarget, handoffReachTarget;
        public GameObject[] zoneBoundaryMarkers;

        public bool lightPowerOn=true;
        [Tooltip("勾选后模拟无影灯光路被遮挡，用于验证遮挡拦截")]
        public bool simulateLightBlocked;

        [NonSerialized] public float bedHeightOffset;
        [NonSerialized] public bool bedHeightAdjusted, leftReachConfirmed, rightReachConfirmed, zoneRuleConfirmed;
        string lastLightSummary;
        bool lastAllReady;

        const string WorkspaceStep="S11";
        const float BedStepMeters=.025f, BedMinOffset=-.10f, BedMaxOffset=.10f;
        static readonly Quaternion InitialOffAxisLampRot=Quaternion.Euler(26f,-18f,-14f);
        static readonly Color SpotValidColor=new Color(1f,.98f,.84f), SpotWarnColor=new Color(.95f,.58f,.22f);

        public float LightSpotError
        {
            get
            {
                if(!lightHeadPivot || !lipomaAnchor) return 9f;
                Vector3 origin=lightHeadPivot.position;
                Vector3 dir=-lightHeadPivot.up;
                if(dir.y>-.15f) return 9f;
                float t=Vector3.Dot(lipomaAnchor.position-origin,Vector3.up)/dir.y;
                if(t<=0f) return 9f;
                Vector3 hitOnPlane=origin+dir*t;
                return Vector3.Distance(new Vector3(hitOnPlane.x,lipomaAnchor.position.y,hitOnPlane.z),lipomaAnchor.position);
            }
        }

        public bool LightBeamOccluded
        {
            get
            {
                if(simulateLightBlocked) return true;
                if(!lightHeadPivot || !lipomaAnchor) return false;
                Vector3 start=lightHeadPivot.position-lightHeadPivot.up*.36f;
                Vector3 toTarget=lipomaAnchor.position-start;
                float dist=toTarget.magnitude;
                if(dist<=.12f) return false;
                int mask=~LayerMask.GetMask("Ignore Raycast","UI");
                var hits=Physics.SphereCastAll(start,.028f,toTarget.normalized,dist-.08f,mask,QueryTriggerInteraction.Ignore);
                bool holdingHandle=lightHandle && (lightHandle.IsHeld() || lightHandle.beingGrabbed);
                // 床旁示教时，手和正在操作的注射器会短暂经过光路。
                bool operating=InField || InExcision || InClosure;
                var playerRoot=((holdingHandle || operating) && intake && intake.rig && intake.rig.player)?intake.rig.player.transform:null;
                foreach(var h in hits)
                {
                    if(!h.collider) continue;
                    var tr=h.collider.transform;
                    if(lightHeadPivot && tr.IsChildOf(lightHeadPivot)) continue;
                    if(lightHandle && tr.IsChildOf(lightHandle.transform)) continue;
                    if(patientReferenceRoot && tr.IsChildOf(patientReferenceRoot)) continue;
                    if(playerRoot && tr.IsChildOf(playerRoot)) continue;
                    if(operating && h.collider.GetComponentInParent<Autohand.Hand>()) continue;
                    if((InExcision || InClosure) && HeldOperativeTool(tr)) continue;
                    if(CurrentStage==Stage.S23 && Syringe && tr.IsChildOf(Syringe.transform) && Syringe.IsHeld()) continue;
                    return true;
                }
                return false;
            }
        }

        public bool LightAimedAtLesion => LightSpotError<=.14f;
        public bool LightingValid => lightPowerOn && LightAimedAtLesion && !LightBeamOccluded;
        public bool BedHeightErgonomic => bedHeightOffset>=-.076f && bedHeightOffset<=.051f;

        public void EnsureWorkspaceRig(Material guideAsset=null,Material spotAsset=null,Material metalAsset=null,Material amberAsset=null)
        {
            if(Application.isPlaying && lightHeadPivot && lightHandle && surgicalSpotLight && instrumentReachTarget && handoffReachTarget)
            {
                BindLightHandleEvents();
                return;
            }
            if(!headSupportSocket) EnsurePositioningRig(null,null,guideAsset,metalAsset,null);
            var room=transform.parent;
            if(!room) return;
            var area=room.Find("B_ProcedureArea");
            if(!area) return;

            var guide=guideAsset?guideAsset:RuntimeOrSharedMat("MarkerGuide",GuideAqua,true);
            var spotMat=spotAsset?spotAsset:RuntimeOrSharedMat("LightSpot",SpotValidColor,true);
            var metal=metalAsset?metalAsset:RuntimeOrSharedMat("Metal",new Color(.48f,.56f,.58f));
            var amber=amberAsset?amberAsset:RuntimeOrSharedMat("SharpsAmber",SpotWarnColor,true);
            int ignoreRay=LayerMask.NameToLayer("Ignore Raycast");
            int grabLayer=LayerMask.NameToLayer("Grabbable");

            if(!surgicalBed) surgicalBed=area.Find("SM_OPR_Bed_02");
            if(surgicalBed && !bedFootprint) bedFootprint=surgicalBed.Find("IntakeFootprint");

            // 校准器械台与交接台至床旁顺手可达范围，并为交接台补齐台面碰撞
            if(!instrumentCartRoot) instrumentCartRoot=room.Find("D_InstrumentCart");
            if(instrumentCartRoot && instrumentCartRoot.localPosition.x<.10f)
                instrumentCartRoot.localPosition=new Vector3(.22f,0f,-.35f);

            if(!handoffTableRoot) handoffTableRoot=room.Find("E_HandoffAndSharps");
            if(handoffTableRoot)
            {
                if(handoffTableRoot.localPosition.x<.10f)
                    handoffTableRoot.localPosition=new Vector3(.18f,0f,.06f);
                var table03=handoffTableRoot.Find("SM_OPR_Table_03");
                if(table03 && !table03.Find("HandoffTableSurface"))
                {
                    var parts=table03.GetComponentsInChildren<Renderer>().Where(r=>r.enabled).ToArray();
                    if(parts.Length>0)
                    {
                        var b=parts[0].bounds;
                        foreach(var p in parts) b.Encapsulate(p.bounds);
                        var surf=new GameObject("HandoffTableSurface").transform;
                        surf.position=new Vector3(b.center.x,b.max.y-.0175f,b.center.z);
                        surf.SetParent(table03,true);
                        surf.gameObject.AddComponent<BoxCollider>().size=new Vector3(b.size.x,.035f,b.size.z);
                    }
                }
            }

            // 搭建无影灯旋转关节、实时聚光灯与可抓灯柄
            var lightGroup=area.Find("SurgicalLight_SourceAndPrimitiveSupport");
            if(lightGroup)
            {
                if(!lightHeadPivot) lightHeadPivot=lightGroup.Find("LightHeadPivot");
                if(!lightHeadPivot)
                {
                    lightHeadPivot=new GameObject("LightHeadPivot").transform;
                    lightHeadPivot.SetParent(lightGroup,false);
                }
                lightHeadPivot.position=new Vector3(.80f,2.26f,.40f);
                lightHeadPivot.rotation=Quaternion.identity;
                var lampMesh=lightGroup.Find("SM_OPR_Surgical_Light_01") ?? lightHeadPivot.Find("SM_OPR_Surgical_Light_01");
                if(lampMesh)
                {
                    if(lampMesh.parent!=lightHeadPivot) lampMesh.SetParent(lightHeadPivot,false);
                    // 对齐 SM_OPR_Surgical_Light_01 侧臂原点偏移，使灯盘圆心与内置中央灯柱同轴对准 LightHeadPivot
                    lampMesh.localPosition=new Vector3(.0024f,-.0876f,.3125f);
                    lampMesh.localRotation=Quaternion.identity;
                    foreach(var col in lampMesh.GetComponentsInChildren<Collider>(true)) col.enabled=false;
                }

                if(!lightHandleSocket) lightHandleSocket=lightHeadPivot.Find("LightHandleSocket");
                if(!lightHandleSocket)
                {
                    lightHandleSocket=new GameObject("LightHandleSocket").transform;
                    lightHandleSocket.SetParent(lightHeadPivot,false);
                }
                lightHandleSocket.localPosition=new Vector3(0f,-.27f,0f);
                lightHandleSocket.localRotation=Quaternion.identity;

                if(!surgicalSpotLight)
                {
                    var spTr=lightHeadPivot.Find("SurgicalSpotLight");
                    if(!spTr)
                    {
                        spTr=new GameObject("SurgicalSpotLight").transform;
                        spTr.SetParent(lightHeadPivot,false);
                    }
                    spTr.localPosition=new Vector3(0f,-.18f,0f);
                    spTr.localRotation=Quaternion.Euler(90f,0f,0f);
                    surgicalSpotLight=spTr.GetComponent<Light>();
                    if(!surgicalSpotLight) surgicalSpotLight=spTr.gameObject.AddComponent<Light>();
                    surgicalSpotLight.type=LightType.Spot;
                    surgicalSpotLight.spotAngle=38f;
                    surgicalSpotLight.innerSpotAngle=22f;
                    surgicalSpotLight.range=3.2f;
                    surgicalSpotLight.intensity=3.0f;
                    surgicalSpotLight.color=new Color(1f,.98f,.93f);
                    surgicalSpotLight.shadows=LightShadows.None;
                }

                if(!lightHandle)
                {
                    var existingHandle=lightGroup.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="SurgicalLightHandle");
                    if(existingHandle) lightHandle=existingHandle.GetComponent<Grabbable>();
                }
                if(!lightHandle)
                {
                    var hGo=new GameObject("SurgicalLightHandle");
                    hGo.transform.SetParent(lightGroup,false);
                    hGo.transform.SetPositionAndRotation(lightHandleSocket.position,lightHandleSocket.rotation);

                    var box=hGo.AddComponent<BoxCollider>();
                    box.size=new Vector3(.052f,.15f,.052f);

                    var rb=hGo.AddComponent<Rigidbody>();
                    rb.mass=.05f; rb.drag=4f; rb.angularDrag=4f;
                    rb.useGravity=false;
                    rb.isKinematic=false;
                    rb.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                    rb.interpolation=RigidbodyInterpolation.Interpolate;

                    lightHandle=hGo.AddComponent<Grabbable>();
                    lightHandle.singleHandOnly=true;
                    lightHandle.allowHeldSwapping=true;
                    lightHandle.parentOnGrab=true;
                    lightHandle.throwPower=0f;
                    lightHandle.makeChildrenGrabbable=true;
                    lightHandle.isGrabbable=false;

                    var gripVis=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    RemoveCollider(gripVis);
                    gripVis.name="HandleGrip";
                    gripVis.transform.SetParent(hGo.transform,false);
                    gripVis.transform.localPosition=Vector3.zero;
                    gripVis.transform.localScale=new Vector3(.044f,.076f,.044f);
                    gripVis.GetComponent<Renderer>().sharedMaterial=guide;

                    var collar=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    RemoveCollider(collar);
                    collar.name="HandleCollar";
                    collar.transform.SetParent(hGo.transform,false);
                    collar.transform.localPosition=new Vector3(0f,.070f,0f);
                    collar.transform.localScale=new Vector3(.062f,.010f,.062f);
                    collar.GetComponent<Renderer>().sharedMaterial=metal;

                    if(grabLayer>=0) foreach(var t in hGo.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=grabLayer;
                }

                if(lightHandle)
                {
                    lightHandle.transform.SetPositionAndRotation(lightHandleSocket.position,lightHandleSocket.rotation);
                    var gripTr=lightHandle.transform.Find("HandleGrip");
                    if(gripTr) gripTr.localScale=new Vector3(.044f,.076f,.044f);
                    var collarTr=lightHandle.transform.Find("HandleCollar");
                    if(collarTr) { collarTr.localPosition=new Vector3(0f,.070f,0f); collarTr.localScale=new Vector3(.062f,.010f,.062f); }
                    var hBox=lightHandle.GetComponent<BoxCollider>();
                    if(hBox) hBox.size=new Vector3(.052f,.15f,.052f);
                    var hRb=lightHandle.GetComponent<Rigidbody>();
                    if(hRb)
                    {
                        hRb.useGravity=false;
                        hRb.isKinematic=false;
                        hRb.drag=4f; hRb.angularDrag=4f;
                        hRb.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                    }
                    lightHandle.parentOnGrab=true;
                    if(lightHandle.heldIgnoreColliders==null) lightHandle.heldIgnoreColliders=new List<Collider>();
                    var handleCol=lightHandle.GetComponent<Collider>();
                    foreach(var col in lightGroup.GetComponentsInChildren<Collider>(true))
                    {
                        // The visual cylinders lose their temporary CapsuleColliders at frame end.
                        if(!col || col.transform.IsChildOf(lightHandle.transform)) continue;
                        if(!lightHandle.heldIgnoreColliders.Contains(col)) lightHandle.heldIgnoreColliders.Add(col);
                        if(Application.isPlaying && handleCol) Physics.IgnoreCollision(handleCol,col,true);
                    }
                }
                BindLightHandleEvents();
            }

            if(!lightSpotDisc)
            {
                var discTr=area.Find("SurgicalLightSpotDisc");
                if(!discTr)
                {
                    var cyl=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    RemoveCollider(cyl);
                    cyl.name="SurgicalLightSpotDisc";
                    discTr=cyl.transform;
                    discTr.SetParent(area,false);
                }
                discTr.localScale=new Vector3(.22f,.001f,.22f);
                if(ignoreRay>=0) discTr.gameObject.layer=ignoreRay;
                discTr.GetComponent<Renderer>().sharedMaterial=spotMat;
                lightSpotDisc=discTr;
                lightSpotDisc.gameObject.SetActive(false);
            }

            // 左右手关键可达检测球（无碰撞体、Ignore Raycast 层，不阻挡任何物理或 UI 射线）
            Transform EnsureReachMarker(string markerName,Vector3 worldPos)
            {
                var m=area.Find(markerName);
                if(!m)
                {
                    var sp=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    RemoveCollider(sp);
                    sp.name=markerName;
                    m=sp.transform;
                    m.SetParent(area,false);
                }
                m.position=worldPos;
                m.localScale=Vector3.one*.065f;
                if(ignoreRay>=0) m.gameObject.layer=ignoreRay;
                m.GetComponent<Renderer>().sharedMaterial=guide;
                m.gameObject.SetActive(false);
                return m;
            }
            instrumentReachTarget=EnsureReachMarker("InstrumentReachTarget",new Vector3(.10f,.96f,.86f));
            handoffReachTarget=EnsureReachMarker("HandoffReachTarget",new Vector3(.02f,.93f,.08f));

            // 教学工作区分区边界环（器械台、交接盘、锐器盒、废物区）
            var markers=new List<GameObject>();
            GameObject EnsureZoneRing(string ringName,Vector3 worldPos,Vector3 scale,Material mat)
            {
                var r=area.Find(ringName);
                if(!r)
                {
                    var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    RemoveCollider(cube);
                    cube.name=ringName;
                    r=cube.transform;
                    r.SetParent(area,false);
                }
                r.position=worldPos;
                r.localScale=scale;
                if(ignoreRay>=0) r.gameObject.layer=ignoreRay;
                r.GetComponent<Renderer>().sharedMaterial=mat;
                r.gameObject.SetActive(false);
                return r.gameObject;
            }
            markers.Add(EnsureZoneRing("ZoneBoundary_InstrumentCart",new Vector3(-.15f,.885f,1.17f),new Vector3(.54f,.005f,.84f),guide));
            markers.Add(EnsureZoneRing("ZoneBoundary_HandoffTray",new Vector3(-.02f,.855f,.07f),new Vector3(.34f,.005f,.26f),guide));
            markers.Add(EnsureZoneRing("ZoneBoundary_SharpsBox",new Vector3(-.33f,1.06f,-.28f),new Vector3(.26f,.008f,.22f),amber));
            markers.Add(EnsureZoneRing("ZoneBoundary_PeripheralPrep",new Vector3(-2.45f,.90f,.70f),new Vector3(.58f,.008f,.88f),amber));
            zoneBoundaryMarkers=markers.ToArray();
        }

        void BindLightHandleEvents()
        {
            if(!lightHandle) return;
            lightHandle.OnBeforeGrabEvent-=OnLightHandleBeforeGrab;
            lightHandle.OnBeforeGrabEvent+=OnLightHandleBeforeGrab;
            lightHandle.OnReleaseEvent-=OnLightHandleReleased;
            lightHandle.OnReleaseEvent+=OnLightHandleReleased;
        }

        void OnLightHandleBeforeGrab(Hand hand,Grabbable grab)
        {
            if(!grab.body) grab.body=grab.GetComponent<Rigidbody>();
            var handleCol=grab.GetComponent<Collider>();
            if(handleCol && lightHeadPivot)
                foreach(var col in lightHeadPivot.parent.GetComponentsInChildren<Collider>(true))
                    if(col && col!=handleCol) Physics.IgnoreCollision(handleCol,col,true);
            grab.body.useGravity=false;
            grab.body.isKinematic=false;
            grab.body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
        }

        void OnLightHandleReleased(Hand hand,Grabbable grab)
        {
            SnapLightHandleToSocket();
            if(CurrentStage==Stage.S11 && CurrentWorkspace==WorkspacePage.Adjust)
                RefreshWorkspaceAdjust();
        }

        void SnapLightHandleToSocket()
        {
            if(!lightHandle || !lightHandleSocket || lightHandle.IsHeld() || lightHandle.beingGrabbed) return;
            if(!lightHandle.body) lightHandle.body=lightHandle.GetComponent<Rigidbody>();
            var room=transform.parent;
            var lightGroup=room?room.Find("B_ProcedureArea/SurgicalLight_SourceAndPrimitiveSupport"):null;
            if(lightGroup && lightHandle.transform.parent!=lightGroup) lightHandle.transform.SetParent(lightGroup,true);
            lightHandle.body.useGravity=false;
            lightHandle.body.isKinematic=false;
            lightHandle.body.velocity=lightHandle.body.angularVelocity=Vector3.zero;
            lightHandle.transform.SetPositionAndRotation(lightHandleSocket.position,lightHandleSocket.rotation);
            lightHandle.body.position=lightHandleSocket.position;
            lightHandle.body.rotation=lightHandleSocket.rotation;
            Physics.SyncTransforms();
        }

        public bool BeginWorkspace()
        {
            if(!PositioningCompleted || CurrentStage==Stage.S11) return false;
            EnsureWorkspaceRig();
            lightPowerOn=true;
            simulateLightBlocked=false;
            bedHeightAdjusted=false;
            leftReachConfirmed=rightReachConfirmed=zoneRuleConfirmed=false;
            WorkspaceCompleted=false;

            if(lightHeadPivot) lightHeadPivot.rotation=InitialOffAxisLampRot;
            if(lightHandle)
            {
                lightHandle.isGrabbable=true;
                SnapLightHandleToSocket();
            }
            UpdateLightBeamVisuals();

            intake.EnsureActions(4);
            if(!intake.Record(WorkspaceStep,"开始调整手术无影灯照明、台面高度并核查工作区","流程")) return false;
            CurrentStage=Stage.S11;
            ShowWorkspace(WorkspacePage.Adjust);
            return true;
        }

        public bool AdjustBedHeight(float deltaMeters)
        {
            if(HandsHoldingAnything())
            {
                intake.Notice("请先松开灯柄或手中物品，持物时禁止升降手术床。",true);
                return false;
            }
            float target=Mathf.Clamp(bedHeightOffset+deltaMeters,BedMinOffset,BedMaxOffset);
            float applied=target-bedHeightOffset;
            if(Mathf.Abs(applied)<.0001f)
            {
                intake.Notice("手术床已达升降行程极限（"+FormatCm(bedHeightOffset)+"）。",true);
                return false;
            }
            Vector3 footprintWorld=bedFootprint?bedFootprint.position:Vector3.zero;
            if(surgicalBed) surgicalBed.position+=Vector3.up*applied;
            if(bedFootprint) bedFootprint.position=new Vector3(footprintWorld.x,.06f,footprintWorld.z);
            if(patientReferenceRoot) patientReferenceRoot.position+=Vector3.up*applied;
            Physics.SyncTransforms();

            bedHeightOffset=target;
            bedHeightAdjusted=true;
            intake.Record(WorkspaceStep,"已调整手术床高度至 "+FormatCm(bedHeightOffset)+"（患者、支撑、遮盖与标记同步升降）");
            UpdateLightBeamVisuals();
            RefreshWorkspaceAdjust();
            intake.Notice(BedHeightErgonomic
                ?"手术床已调至 "+FormatCm(bedHeightOffset)+"，床、支撑、患者、术区标记与腕带已同步升降。"
                :"当前床高 "+FormatCm(bedHeightOffset)+" 偏离推荐区间（-7.5 ~ +5.0 cm），请调回顺手高度。",!BedHeightErgonomic);
            return true;
        }

        static string FormatCm(float meters)
        {
            float cm=meters*100f;
            return (cm>=0f?"+":"")+cm.ToString("F1")+" cm";
        }

        void UpdateWorkspace()
        {
            if(CurrentStage!=Stage.S11 || intake.Busy) return;

            if(lightHandle && lightHeadPivot)
            {
                bool held=lightHandle.IsHeld() || lightHandle.beingGrabbed;
                if(held)
                {
                    Vector3 dir=(lightHandle.transform.position-lightHeadPivot.position).normalized;
                    if(dir.y>-.38f) { dir.y=-.38f; dir.Normalize(); }
                    lightHeadPivot.rotation=Quaternion.FromToRotation(Vector3.down,dir);
                }
            }

            UpdateLightBeamVisuals();

            if(CurrentWorkspace==WorkspacePage.Adjust)
            {
                var p=intake.rig.player;
                if(!leftReachConfirmed && instrumentReachTarget && p.handLeft && !p.handLeft.holdingObj)
                {
                    Vector3 lp=p.handLeft.palmTransform?p.handLeft.palmTransform.position:p.handLeft.transform.position;
                    if(Vector3.Distance(lp,instrumentReachTarget.position)<=.19f)
                    {
                        leftReachConfirmed=true;
                        PulseHaptic(true,.25f,.07f);
                        instrumentReachTarget.gameObject.SetActive(false);
                        intake.Record(WorkspaceStep,"左手已自然触达左侧器械台近端关键区");
                        RefreshWorkspaceAdjust();
                        intake.Notice("左手器械台可达性已确认！请继续核对右手交接盘可达性、照明与台高。");
                    }
                }
                if(!rightReachConfirmed && handoffReachTarget && p.handRight && !p.handRight.holdingObj)
                {
                    Vector3 rp=p.handRight.palmTransform?p.handRight.palmTransform.position:p.handRight.transform.position;
                    if(Vector3.Distance(rp,handoffReachTarget.position)<=.19f)
                    {
                        rightReachConfirmed=true;
                        PulseHaptic(false,.25f,.07f);
                        handoffReachTarget.gameObject.SetActive(false);
                        intake.Record(WorkspaceStep,"右手已自然触达右侧交接盘近端关键区");
                        RefreshWorkspaceAdjust();
                        intake.Notice("右手交接盘可达性已确认！全部四项达标并松手后可进入分区边界核对。");
                    }
                }

                string curSummary=LightStatusSummary();
                bool curReady=LightingValid && bedHeightAdjusted && BedHeightErgonomic && leftReachConfirmed && rightReachConfirmed;
                if(curSummary!=lastLightSummary || curReady!=lastAllReady)
                    RefreshWorkspaceAdjust();
            }
        }

        void UpdateLightBeamVisuals()
        {
            if(surgicalSpotLight)
            {
                surgicalSpotLight.enabled=lightPowerOn;
                surgicalSpotLight.intensity=!lightPowerOn?0f:LightBeamOccluded?1.1f:3.2f;
            }
            if(!lightSpotDisc || !lightHeadPivot || !operationSiteRoot) return;
            if(!lightPowerOn || CurrentStage!=Stage.S11 || CurrentWorkspace==WorkspacePage.Finished)
            {
                lightSpotDisc.gameObject.SetActive(false);
                return;
            }
            Vector3 origin=lightHeadPivot.position;
            Vector3 dir=-lightHeadPivot.up;
            if(dir.y>-.15f) { lightSpotDisc.gameObject.SetActive(false); return; }
            float planeY=lipomaAnchor?lipomaAnchor.position.y:operationSiteRoot.position.y;
            float t=(planeY-origin.y)/dir.y;
            if(t<=0f) { lightSpotDisc.gameObject.SetActive(false); return; }
            lightSpotDisc.gameObject.SetActive(true);
            lightSpotDisc.position=origin+dir*t+Vector3.up*.003f;
            lightSpotDisc.rotation=operationSiteRoot.rotation;
            var rend=lightSpotDisc.GetComponent<Renderer>();
            if(rend) rend.material.color=(LightAimedAtLesion && !LightBeamOccluded)?SpotValidColor:SpotWarnColor;
        }

        string LightStatusSummary()
        {
            if(!lightPowerOn) return "已关灯（病灶视野暗，不可跳过照明要求）";
            if(LightBeamOccluded) return "光路被遮挡（可见性不足，请移开遮挡）";
            if(!LightAimedAtLesion) return "光斑偏离病灶 "+(LightSpotError*100f).ToString("F0")+" cm（请抓上方灯柄对准上背）";
            return "已对准上背病灶（光斑居中、无遮挡）";
        }

        void RefreshWorkspaceAdjust()
        {
            if(CurrentStage!=Stage.S11 || CurrentWorkspace!=WorkspacePage.Adjust) return;
            if(instrumentReachTarget) instrumentReachTarget.gameObject.SetActive(!leftReachConfirmed);
            if(handoffReachTarget) handoffReachTarget.gameObject.SetActive(!rightReachConfirmed);
            SetZoneMarkers(false);

            bool allReady=LightingValid && bedHeightAdjusted && BedHeightErgonomic && leftReachConfirmed && rightReachConfirmed;
            lastLightSummary=LightStatusSummary();
            lastAllReady=allReady;
            intake.Layout("S11  调整照明与工作区",allReady?1:0,3,true);
            intake.heading.text=allReady?"照明、台高与双手可达性已达标":"调灯、调床高并测试左右手可达性";
            intake.description.text=
                "无影灯照明    "+lastLightSummary+
                "\n手术床高度    "+(bedHeightAdjusted?"已校准 "+FormatCm(bedHeightOffset)+(BedHeightErgonomic?"（患者/支撑/标记同步）":"（超舒适区间）"):"待升降校准（当前 "+FormatCm(bedHeightOffset)+"）")+
                "\n双手可达性    左器械台 "+(leftReachConfirmed?"已触达":"待左手碰青色球")+"  /  右交接盘 "+(rightReachConfirmed?"已触达":"待右手碰青色球");

            var labels=new[]{"下一步：分区","床高 +2.5cm","床高 -2.5cm",lightPowerOn?"测试关灯":"开启无影灯"};
            for(int i=0;i<labels.Length && i<intake.actions.Length;i++)
                intake.actions[i].GetComponentInChildren<UnityEngine.UI.Text>(true).text=labels[i];
            intake.Highlight(allReady?0:!lightPowerOn?3:1);

            SyncBoard("S11 调整照明与工作区",
                "照明 "+(LightingValid?"达标":!lightPowerOn?"已关灯":LightBeamOccluded?"被遮挡":"待对焦")+"  ·  床高 "+FormatCm(bedHeightOffset)+"  ·  可达 左"+(leftReachConfirmed?"✓":"…")+"/右"+(rightReachConfirmed?"✓":"…"),
                "遮挡、关灯或仍持物时禁止换位推进");
        }

        void SetZoneMarkers(bool active)
        {
            if(zoneBoundaryMarkers==null) return;
            foreach(var m in zoneBoundaryMarkers) if(m) m.SetActive(active);
        }

        void ChooseWorkspace(int option)
        {
            switch(CurrentWorkspace)
            {
                case WorkspacePage.Adjust:
                    if(option==1) { AdjustBedHeight(BedStepMeters); return; }
                    if(option==2) { AdjustBedHeight(-BedStepMeters); return; }
                    if(option==3)
                    {
                        lightPowerOn=!lightPowerOn;
                        UpdateLightBeamVisuals();
                        intake.Record(WorkspaceStep,lightPowerOn?"已开启手术无影灯":"已关闭手术无影灯（照明不足）");
                        RefreshWorkspaceAdjust();
                        intake.Notice(lightPowerOn?"无影灯已开启，请确认光斑对准上背部病灶。":"无影灯已关闭。关灯状态下不能跳过术区照明要求。",!lightPowerOn);
                        return;
                    }

                    if(HandsHoldingAnything())
                    {
                        if(intake.Record(WorkspaceStep,"仍握持灯柄或物品时尝试推进步骤","错误"))
                            intake.Notice("持物锁定    请先松开灯柄或手中物品，持物时禁止切换步骤或换位。",true);
                        return;
                    }
                    if(!lightPowerOn)
                    {
                        if(intake.Record(WorkspaceStep,"关灯状态下试图跳过照明暴露要求","错误"))
                            intake.Notice("照明不足    手术灯处于关闭状态，不能跳过病灶照明暴露要求！",true);
                        return;
                    }
                    if(LightBeamOccluded)
                    {
                        if(intake.Record(WorkspaceStep,"无影灯光路被遮挡时试图继续","错误"))
                            intake.Notice("视野被遮挡    无影灯至术区光路被遮挡，请移开遮挡物确保病灶清晰可见！",true);
                        return;
                    }
                    if(!LightAimedAtLesion)
                    {
                        if(intake.Record(WorkspaceStep,"无影灯尚未对准上背部病灶即尝试继续","提示"))
                            intake.Notice("对光未达标    请伸手握持头顶前方的青色无影灯柄，将光斑拉至上背部切口标记处。",true);
                        return;
                    }
                    if(!bedHeightAdjusted || !BedHeightErgonomic)
                    {
                        if(intake.Record(WorkspaceStep,"手术床高度尚未校准至舒适区间即尝试继续","提示"))
                            intake.Notice("台高待校准    请点击「床高 +2.5cm / -2.5cm」校准顺手高度（推荐 -7.5 ~ +5.0 cm）。",true);
                        return;
                    }
                    if(!leftReachConfirmed || !rightReachConfirmed)
                    {
                        string miss=(!leftReachConfirmed && !rightReachConfirmed)?"左侧器械台与右侧交接盘":(!leftReachConfirmed?"左侧器械台":"右侧交接盘");
                        if(intake.Record(WorkspaceStep,"尚未验证双手可达性："+miss,"提示"))
                            intake.Notice("可达性待测    请空手伸向"+miss+"上方的青色定位球确认顺手可及。",true);
                        return;
                    }
                    if(!intake.Record(WorkspaceStep,"无影灯对光、手术床高度及左右手器械台/交接盘可达性均已核实")) return;
                    ShowWorkspace(WorkspacePage.Zones);
                    break;

                case WorkspacePage.Zones:
                    if(option==2) { ShowWorkspace(WorkspacePage.Adjust); return; }
                    if(option==1)
                    {
                        if(intake.Record(WorkspaceStep,"误选无菌穿戴后仍可随意触碰外围非无菌物品","错误"))
                            intake.Notice("分区规则错误    穿戴无菌衣套后严禁直接触碰外围清洁柜与废物桶，非无菌事务须由护士配合！",true);
                        return;
                    }
                    if(HandsHoldingAnything() || !LightingValid || !BedHeightErgonomic)
                    {
                        intake.Notice("照明状态、床高或空手条件已改变，请先返回核查照明无遮挡且双手空闲。",true);
                        ShowWorkspace(WorkspacePage.Adjust);
                        return;
                    }
                    if(!intake.Record(WorkspaceStep,"已完成无影灯照明、台高同步调节、双手可达性及工作区分区边界核实","完成")) return;
                    zoneRuleConfirmed=true;
                    WorkspaceCompleted=true;
                    if(lightHandle) lightHandle.isGrabbable=false;
                    SetZoneMarkers(false);
                    intake.Nurse();
                    ShowWorkspace(WorkspacePage.Finished);
                    break;

                case WorkspacePage.Finished:
                    if(option==1) { intake.rig.ReturnToHall(); return; }
                    BeginSignIn();
                    break;
            }
        }

        void ShowWorkspace(WorkspacePage page)
        {
            CurrentWorkspace=page;
            UpdateLightBeamVisuals();
            if(page==WorkspacePage.Adjust)
            {
                intake.Content("调灯、调床高并测试左右手可达性","",
                    (Guided?"抓头顶前方灯柄将光斑拉至上背标记处，微调床高，并用左右手分别触碰两侧青色球。":"请完成无影灯对焦、台面高度校准与两侧台面可达性确认。")+Unreviewed,
                    "下一步：分区","床高 +2.5cm","床高 -2.5cm",lightPowerOn?"测试关灯":"开启无影灯");
                RefreshWorkspaceAdjust();
                return;
            }

            if(instrumentReachTarget) instrumentReachTarget.gameObject.SetActive(false);
            if(handoffReachTarget) handoffReachTarget.gameObject.SetActive(false);

            if(page==WorkspacePage.Zones)
            {
                SetZoneMarkers(Guided);
                intake.Layout("S11  调整照明与工作区",1,3,true);
                SyncBoard("S11 调整照明与工作区",
                    "照明 达标  ·  床高 "+FormatCm(bedHeightOffset)+"  ·  双手可达 已确认",
                    "区分无菌操作近区与外围非无菌物品");
                intake.Content("确认工作区分区与无菌接触原则",
                    "近端操作区    上背部术区  ·  D 左侧无菌器械台  ·  E 右侧交接盘与琥珀色锐器盒\n外围辅助区    C 清洁备物与手卫生区  ·  护士侧标本封装台与医疗/普通废物桶",
                    (Guided?"确认各台面与锐器盒位置，并选择进入无菌阶段后的接触边界规则。":"请选择无菌阶段的工作区接触原则。")+Unreviewed,
                    "无菌区外请护士配合","穿戴后自取外围物品","返回调灯与台高");
                return;
            }

            SetZoneMarkers(false);
            intake.Layout("S11  调整照明与工作区",2,3,true);
            SyncBoard("S11 调整照明与工作区",
                "无影灯 已对焦  ·  床高 "+FormatCm(bedHeightOffset)+"  ·  可达与分区 已核实",
                "下一步 S12 麻醉前核查 Sign In");
            intake.Content("照明与工作区调整完成",
                "已对光          无影灯直射上背病灶（光路无遮挡、视野清晰）\n已调床          床高 "+FormatCm(bedHeightOffset)+"（患者、双支撑、盖布与标记同步）\n已核查          左右手可达器械台与交接盘，无菌与外围边界明确\n下一步          S12  麻醉前核查 Sign In（首次团队核查）",
                "可继续首次团队核查 Sign In，或返回大厅查看本轮 S05–S11 记录（病例仍未完成）。",
                "继续 S12 首次核查","返回大厅复盘");
        }
    }
}
