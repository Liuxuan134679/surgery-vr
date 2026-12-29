using System;
using System.Collections.Generic;
using System.Linq;
using Autohand;
using UnityEngine;
using UnityEngine.XR;

namespace ShuQi.VR
{
    // S09 检查病灶并确认部位标记 + 统一患者参考坐标系（PatientReferenceRoot / OperationSiteRoot）。
    // 让腕带、病灶、4 个状态锚点及绘制笔迹共享 1:1 等比例患者局部坐标，后续 S10 摆位与 S11 调床高时零漂移贴合。
    public sealed partial class PreopCheck
    {
        public enum SiteMarkPage { Region, Palpate, Draw, Finished }
        public SiteMarkPage CurrentSiteMark { get; private set; }
        public bool SiteMarkCompleted { get; private set; }

        [Header("患者参考坐标系与 S09 病灶标记引用（可由菜单预配置或运行时自动校准）")]
        public Transform patientReferenceRoot;
        public Transform operationSiteRoot;
        public Transform backPatch;
        public Transform lesionDome;
        public Transform incisionAnchor, lipomaAnchor, closureAnchor, dressingAnchor;
        public Transform markingLayer;
        public LineRenderer inkTrail;
        public Renderer palpationRing;
        public Renderer[] templateDots;
        public SkinMarkerPen markerPen;

        [NonSerialized] public bool siteRegionConfirmed, lesionPalpated, markCompleted;
        readonly List<Vector3> inkPoints=new List<Vector3>();
        readonly bool[] checkpointHit=new bool[5];
        float palpateHoldTime, wrongPalpateCooldown, wrongStrokeCooldown;
        bool guidanceShown;
        int lastCoveredShown=-1;
        bool lastPenHeldShown;

        const string SiteMarkStep="S09";
        static readonly float[] TemplateZ={-.022f,-.011f,0f,.011f,.022f};
        static readonly Color GuideAqua=new Color(.28f,.92f,.82f), MarkViolet=new Color(.42f,.24f,.88f), RingReady=new Color(.24f,.86f,.74f);

        public int CoveredCount
        {
            get
            {
                int hits=0;
                foreach(bool hit in checkpointHit) if(hit) hits++;
                return hits;
            }
        }
        public int InkPointCount => inkPoints.Count;

        // 上背部局部皮肤与浅表脂肪瘤隆起表面的精确等比例高度（单位：米，OperationSiteRoot 局部坐标）
        public float SurfaceHeight(float localX,float localZ)
        {
            float nx=localX/.016f, nz=localZ/.017f;
            float d2=nx*nx+nz*nz;
            float dome=d2<1f?.0105f+.0105f*Mathf.Sqrt(1f-d2):.007f;
            return Mathf.Max(.007f,dome);
        }

        static void RemoveCollider(GameObject go)
        {
            var col=go.GetComponent<Collider>();
            if(!col) return;
            if(Application.isPlaying) Destroy(col); else DestroyImmediate(col);
        }

        static Material RuntimeOrSharedMat(string assetRel,Color fallback,bool unlit=false)
        {
            var shader=Shader.Find(unlit?"Universal Render Pipeline/Unlit":"Universal Render Pipeline/Lit");
            if(!shader) shader=Shader.Find("Sprites/Default");
            var m=new Material(shader);
            if(m.HasProperty("_BaseColor")) m.SetColor("_BaseColor",fallback);
            m.color=fallback;
            return m;
        }

        // 建立 1:1 患者参考坐标系、校准 4 个预留锚点，并准备床旁教学标记笔与局部表面绘制层。
        public void EnsureSiteRig(Material violetAsset=null,Material aquaAsset=null,Material standAsset=null,Material barrelAsset=null)
        {
            var room=transform.parent;
            if(!room) return;
            var area=room.Find("B_ProcedureArea");
            if(!area) return;

            var patient=room.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Patient_Prone_SourceModel");
            if(!patient) return;

            if(!patientReferenceRoot) patientReferenceRoot=area.Find("PatientReferenceRoot");
            if(!patientReferenceRoot)
            {
                var go=new GameObject("PatientReferenceRoot");
                go.transform.SetParent(area,false);
                go.transform.SetPositionAndRotation(patient.position,Quaternion.identity);
                go.transform.localScale=Vector3.one;
                patientReferenceRoot=go.transform;
            }

            if(patient.parent!=patientReferenceRoot) patient.SetParent(patientReferenceRoot,true);
            var intakeComp=intake?intake:GetComponent<ProcedureIntake>();
            if(intakeComp && intakeComp.band && intakeComp.band.parent!=patientReferenceRoot)
                intakeComp.band.SetParent(patientReferenceRoot,true);

            if(!backPatch) backPatch=room.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="BackOperationPatch_PrimitivePlaceholder");
            if(!backPatch) return;
            if(!lesionDome) lesionDome=backPatch.Find("LesionMarker_PrimitivePlaceholder");

            if(!operationSiteRoot) operationSiteRoot=patientReferenceRoot.Find("OperationSiteRoot");
            if(!operationSiteRoot)
            {
                var site=new GameObject("OperationSiteRoot");
                site.transform.SetPositionAndRotation(backPatch.position,backPatch.rotation);
                site.transform.SetParent(patientReferenceRoot,true);
                site.transform.localScale=Vector3.one;
                operationSiteRoot=site.transform;
            }
            if(backPatch.parent!=operationSiteRoot) backPatch.SetParent(operationSiteRoot,true);

            // 将 4 个状态锚点从非等比缩放块移至 1:1 米制 OperationSiteRoot 下并逐个校准位置
            Transform CalibrateAnchor(string anchorName,Vector3 localMeters)
            {
                var a=room.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==anchorName);
                if(!a) a=new GameObject(anchorName).transform;
                if(a.parent!=operationSiteRoot) a.SetParent(operationSiteRoot,false);
                a.localPosition=localMeters;
                a.localRotation=Quaternion.identity;
                a.localScale=Vector3.one;
                return a;
            }
            lipomaAnchor=CalibrateAnchor("LipomaStateAnchor",new Vector3(0f,.0105f,0f));
            incisionAnchor=CalibrateAnchor("IncisionStateAnchor",new Vector3(0f,.0210f,0f));
            closureAnchor=CalibrateAnchor("ClosureStateAnchor",new Vector3(0f,.0085f,0f));
            dressingAnchor=CalibrateAnchor("DressingStateAnchor",new Vector3(0f,.0145f,0f));

            var violet=violetAsset?violetAsset:RuntimeOrSharedMat("MarkerViolet",MarkViolet,true);
            var aqua=aquaAsset?aquaAsset:RuntimeOrSharedMat("MarkerGuide",GuideAqua,true);
            var metal=standAsset?standAsset:RuntimeOrSharedMat("StandMetal",new Color(.46f,.55f,.57f));
            var white=barrelAsset?barrelAsset:RuntimeOrSharedMat("PenWhite",new Color(.93f,.97f,.96f));

            if(!markingLayer) markingLayer=operationSiteRoot.Find("MarkingLayer");
            if(!markingLayer)
            {
                var layerGo=new GameObject("MarkingLayer");
                layerGo.transform.SetParent(operationSiteRoot,false);
                layerGo.transform.localPosition=Vector3.zero;
                layerGo.transform.localRotation=Quaternion.identity;
                layerGo.transform.localScale=Vector3.one;
                markingLayer=layerGo.transform;
            }

            if(!palpationRing)
            {
                var existingRing=markingLayer.Find("PalpationRing");
                if(existingRing) palpationRing=existingRing.GetComponent<Renderer>();
                else
                {
                    var ring=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    RemoveCollider(ring);
                    ring.name="PalpationRing";
                    ring.transform.SetParent(markingLayer,false);
                    ring.transform.localPosition=new Vector3(0f,.0082f,0f);
                    ring.transform.localScale=new Vector3(.052f,.0008f,.056f);
                    palpationRing=ring.GetComponent<Renderer>();
                    palpationRing.sharedMaterial=aqua;
                }
                if(violetAsset && palpationRing && aquaAsset) palpationRing.sharedMaterial=aquaAsset;
            }
            else if(aquaAsset) palpationRing.sharedMaterial=aquaAsset;

            if(templateDots==null || templateDots.Length!=TemplateZ.Length || templateDots.Any(d=>!d))
            {
                templateDots=new Renderer[TemplateZ.Length];
                for(int i=0;i<TemplateZ.Length;i++)
                {
                    string dotName="TemplateDot"+i;
                    var dot=markingLayer.Find(dotName);
                    if(!dot)
                    {
                        var s=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        RemoveCollider(s);
                        s.name=dotName;
                        dot=s.transform;
                        dot.SetParent(markingLayer,false);
                    }
                    float z=TemplateZ[i];
                    dot.localPosition=new Vector3(0f,SurfaceHeight(0f,z)+.0014f,z);
                    dot.localScale=new Vector3(.0065f,.0022f,.0065f);
                    templateDots[i]=dot.GetComponent<Renderer>();
                    templateDots[i].sharedMaterial=aqua;
                }
            }
            else if(aquaAsset)
            {
                foreach(var d in templateDots) if(d) d.sharedMaterial=aquaAsset;
            }

            if(!inkTrail)
            {
                var trailTr=markingLayer.Find("InkTrail");
                if(!trailTr)
                {
                    var trailGo=new GameObject("InkTrail");
                    trailGo.transform.SetParent(markingLayer,false);
                    trailTr=trailGo.transform;
                }
                inkTrail=trailTr.GetComponent<LineRenderer>();
                if(!inkTrail) inkTrail=trailTr.gameObject.AddComponent<LineRenderer>();
                inkTrail.useWorldSpace=false;
                inkTrail.alignment=LineAlignment.View;
                trailTr.localRotation=Quaternion.identity;
                inkTrail.startWidth=inkTrail.endWidth=.0048f;
                inkTrail.numCapVertices=4;
                inkTrail.numCornerVertices=4;
                inkTrail.positionCount=0;
                inkTrail.sharedMaterial=violet;
                inkTrail.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                inkTrail.receiveShadows=false;
            }
            else if(violetAsset) inkTrail.sharedMaterial=violetAsset;

            // 床旁非无菌教学标记笔架与可抓取标记笔（位于术者左前方腰部高度，不遮挡面板射线）
            var stand=area.Find("BedsideMarkerStand");
            if(!stand)
            {
                stand=new GameObject("BedsideMarkerStand").transform;
                stand.SetParent(area,false);
                stand.position=intake.bedsideStand.TransformPoint(-.35f,0,.14f);

                var post=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                RemoveCollider(post);
                post.name="Pedestal";
                post.transform.SetParent(stand,false);
                post.transform.localPosition=new Vector3(0f,.43f,0f);
                post.transform.localScale=new Vector3(.045f,.43f,.045f);
                post.GetComponent<Renderer>().sharedMaterial=metal;

                var foot=new GameObject("MarkerStandFootprint");
                foot.transform.SetParent(stand,false);
                foot.transform.localPosition=new Vector3(0f,.06f,0f);
                foot.AddComponent<BoxCollider>().size=new Vector3(.24f,.12f,.24f);

                var top=GameObject.CreatePrimitive(PrimitiveType.Cube);
                top.name="TrayTop";
                top.transform.SetParent(stand,false);
                top.transform.localPosition=new Vector3(0f,.875f,0f);
                top.transform.localScale=new Vector3(.22f,.024f,.22f);
                top.GetComponent<Renderer>().sharedMaterial=white;

                var cradle=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                RemoveCollider(cradle);
                cradle.name="PenRing";
                cradle.transform.SetParent(stand,false);
                cradle.transform.localPosition=new Vector3(0f,.888f,0f);
                cradle.transform.localScale=new Vector3(.15f,.0015f,.15f);
                cradle.GetComponent<Renderer>().sharedMaterial=aqua;

                var home=new GameObject("PenHome").transform;
                home.SetParent(stand,false);
                home.localPosition=new Vector3(0f,.902f,0f);
                home.localRotation=Quaternion.Euler(0f,90f,0f);
            }

            if(!markerPen)
            {
                var existingPen=area.GetComponentInChildren<SkinMarkerPen>(true);
                if(existingPen) markerPen=existingPen;
            }
            if(!markerPen)
            {
                var home=stand.Find("PenHome");
                var penGo=new GameObject("TeachingMarkerPen");
                penGo.transform.SetParent(area,false);
                penGo.transform.SetPositionAndRotation(home.position,home.rotation);

                var box=penGo.AddComponent<BoxCollider>();
                box.center=new Vector3(0f,0f,-.004f);
                box.size=new Vector3(.018f,.018f,.132f);

                var rb=penGo.AddComponent<Rigidbody>();
                rb.mass=.025f; rb.drag=.15f; rb.angularDrag=.8f;
                rb.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                rb.interpolation=RigidbodyInterpolation.Interpolate;

                var grab=penGo.AddComponent<Grabbable>();
                grab.singleHandOnly=true;
                grab.allowHeldSwapping=true;
                grab.throwPower=.35f;
                grab.makeChildrenGrabbable=true;

                void Part(string partName,PrimitiveType type,Vector3 pos,Vector3 rot,Vector3 scale,Material mat)
                {
                    var p=GameObject.CreatePrimitive(type);
                    RemoveCollider(p);
                    p.name=partName;
                    p.transform.SetParent(penGo.transform,false);
                    p.transform.localPosition=pos;
                    p.transform.localEulerAngles=rot;
                    p.transform.localScale=scale;
                    p.GetComponent<Renderer>().sharedMaterial=mat;
                }
                Part("Barrel",PrimitiveType.Cylinder,new Vector3(0f,0f,-.008f),new Vector3(90f,0f,0f),new Vector3(.013f,.056f,.013f),white);
                Part("GripBand",PrimitiveType.Cylinder,new Vector3(0f,0f,.036f),new Vector3(90f,0f,0f),new Vector3(.0145f,.014f,.0145f),violet);
                Part("Nib",PrimitiveType.Sphere,new Vector3(0f,0f,.068f),Vector3.zero,new Vector3(.006f,.006f,.016f),violet);

                var tip=new GameObject("PenTip").transform;
                tip.SetParent(penGo.transform,false);
                tip.localPosition=new Vector3(0f,0f,.074f);

                int grabLayer=LayerMask.NameToLayer("Grabbable");
                if(grabLayer>=0) foreach(var t in penGo.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=grabLayer;

                markerPen=penGo.AddComponent<SkinMarkerPen>();
                markerPen.home=home;
                markerPen.penTip=tip;
                var ringTr=stand.Find("PenRing");
                if(ringTr) markerPen.standRing=ringTr.GetComponent<Renderer>();
            }

            SetSiteVisuals(false,false);
        }

        void SetSiteVisuals(bool showPalpation,bool showTemplate)
        {
            if(palpationRing) palpationRing.gameObject.SetActive(showPalpation);
            if(templateDots!=null)
                for(int i=0;i<templateDots.Length;i++)
                    if(templateDots[i]) templateDots[i].gameObject.SetActive(showTemplate);
        }

        public bool BeginSiteMark()
        {
            if(!ConsentCompleted || CurrentStage==Stage.S09) return false;
            EnsureSiteRig();
            siteRegionConfirmed=lesionPalpated=markCompleted=false;
            SiteMarkCompleted=false;
            guidanceShown=false;
            palpateHoldTime=wrongPalpateCooldown=wrongStrokeCooldown=0f;
            lastCoveredShown=-1;
            ClearInkData();
            intake.EnsureActions(4);
            if(!intake.Record(SiteMarkStep,"开始检查上背部病灶并进行部位标记","流程")) return false;
            CurrentStage=Stage.S09;
            ShowSiteMark(SiteMarkPage.Region);
            return true;
        }

        void ClearInkData()
        {
            inkPoints.Clear();
            for(int i=0;i<checkpointHit.Length;i++)
            {
                checkpointHit[i]=false;
                if(templateDots!=null && i<templateDots.Length && templateDots[i])
                    templateDots[i].material.color=GuideAqua;
            }
            if(inkTrail) inkTrail.positionCount=0;
            markCompleted=false;
        }

        bool HandsHoldingAnything()
        {
            var p=intake.rig.player;
            return p.handLeft.holdingObj || p.handRight.holdingObj || p.handLeft.IsGrabbing() || p.handRight.IsGrabbing();
        }

        static void PulseHaptic(bool leftHand,float amplitude=.25f,float duration=.08f)
        {
            var node=leftHand?XRNode.LeftHand:XRNode.RightHand;
            var device=InputDevices.GetDeviceAtXRNode(node);
            if(device.isValid && device.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                device.SendHapticImpulse(0u,amplitude,duration);
        }

        void UpdateSiteMark()
        {
            if(CurrentStage!=Stage.S09 || intake.Busy || !operationSiteRoot) return;
            if(wrongPalpateCooldown>0f) wrongPalpateCooldown-=Time.deltaTime;
            if(wrongStrokeCooldown>0f) wrongStrokeCooldown-=Time.deltaTime;

            if(CurrentSiteMark==SiteMarkPage.Palpate && !lesionPalpated)
            {
                UpdatePalpation();
            }
            else if(CurrentSiteMark==SiteMarkPage.Draw)
            {
                UpdatePenStroke();
                bool held=markerPen && markerPen.IsHeld;
                if(lastCoveredShown!=CoveredCount || lastPenHeldShown!=held)
                {
                    RefreshDrawStatus();
                }
            }
        }

        void UpdatePalpation()
        {
            var p=intake.rig.player;
            bool touchingLesion=false;
            bool touchingLeft=false;

            foreach(bool isLeft in new[]{false,true})
            {
                var hand=isLeft?p.handLeft:p.handRight;
                if(!hand) continue;
                Vector3 probe=hand.palmTransform?hand.palmTransform.position:hand.transform.position;
                if(hand.fingers!=null)
                {
                    var idx=hand.fingers.FirstOrDefault(f=>f && f.fingerType==FingerEnum.index && f.tip);
                    if(idx && Vector3.Distance(idx.tip.position,lipomaAnchor.position)<Vector3.Distance(probe,lipomaAnchor.position))
                        probe=idx.tip.position;
                }
                Vector3 local=operationSiteRoot.InverseTransformPoint(probe);
                float surf=SurfaceHeight(local.x,local.z);
                float above=local.y-surf;
                float planar=new Vector2(local.x,local.z).magnitude;

                if(above>-.035f && above<=.055f)
                {
                    if(planar<=.075f)
                    {
                        if(hand.holdingObj)
                        {
                            if(wrongPalpateCooldown<=0f)
                            {
                                wrongPalpateCooldown=1.2f;
                                intake.Notice("请先放下手中物品，保持空手轻触上背部包块完成示意触诊。",true);
                            }
                            palpateHoldTime=0f;
                            return;
                        }
                        touchingLesion=true;
                        touchingLeft=isLeft;
                        break;
                    }
                    if(planar>=.11f && planar<=.45f && wrongPalpateCooldown<=0f)
                    {
                        wrongPalpateCooldown=1.5f;
                        if(intake.Record(SiteMarkStep,"触诊位置偏离上背部病灶区（错区触碰无效）","提示"))
                            intake.Notice("错区触碰    当前位置不在上背部包块处，请轻触上背部隆起病灶。",true);
                    }
                }
            }

            if(!touchingLesion) { palpateHoldTime=0f; return; }
            palpateHoldTime+=Time.deltaTime;
            if(palpateHoldTime<.20f) return;

            if(!intake.Record(SiteMarkStep,"已完成上背部浅表肿物示意触诊，边界清楚、活动度可")) { palpateHoldTime=0f; return; }
            lesionPalpated=true;
            PulseHaptic(touchingLeft,.35f,.12f);
            if(palpationRing) palpationRing.material.color=RingReady;
            ShowSiteMark(SiteMarkPage.Draw);
            intake.Notice("触诊确认：上背部单发浅表包块边界清楚。请拿起床旁标记笔沿模板绘制。");
        }

        void UpdatePenStroke()
        {
            if(!markerPen || !markerPen.IsHeld || !markerPen.penTip) return;
            Vector3 local=operationSiteRoot.InverseTransformPoint(markerPen.penTip.position);
            float surf=SurfaceHeight(local.x,local.z);
            float above=local.y-surf;

            // 空挥判定：笔尖高于皮肤表面 1.8 cm 以上或穿透下方无效区，不产生笔迹也不累计进度
            if(above>.018f || above<-.030f) return;

            // 错区落笔判定：已接触体表，但超出病灶计划切口走廊（|x|>2.6cm 或 |z|>4.2cm）
            if(Mathf.Abs(local.x)>.026f || Mathf.Abs(local.z)>.042f)
            {
                if(new Vector2(local.x,local.z).magnitude<=.48f && wrongStrokeCooldown<=0f)
                {
                    wrongStrokeCooldown=1.5f;
                    if(intake.Record(SiteMarkStep,"标记笔落点偏离上背部病灶模板（错区落笔无效）","错误"))
                        intake.Notice("错区无效    落笔位置偏离上背部病灶计划线，请沿病灶示教点线紧贴皮肤绘制。",true);
                }
                return;
            }

            Vector3 projected=new Vector3(local.x,surf+.0025f,local.z);
            if(inkPoints.Count==0 || Vector3.Distance(inkPoints[inkPoints.Count-1],projected)>=.003f)
            {
                inkPoints.Add(projected);
                if(inkTrail)
                {
                    inkTrail.positionCount=inkPoints.Count;
                    inkTrail.SetPosition(inkPoints.Count-1,projected);
                }
            }

            var holder=markerPen.HoldingHand;
            bool leftHeld=holder && holder.left;
            bool newlyHit=false;
            for(int i=0;i<TemplateZ.Length;i++)
            {
                if(checkpointHit[i]) continue;
                if(Vector2.Distance(new Vector2(local.x,local.z),new Vector2(0f,TemplateZ[i]))<=.016f)
                {
                    checkpointHit[i]=true;
                    newlyHit=true;
                    if(templateDots!=null && i<templateDots.Length && templateDots[i])
                    {
                        templateDots[i].gameObject.SetActive(true);
                        templateDots[i].material.color=MarkViolet;
                    }
                }
            }

            if(newlyHit) PulseHaptic(leftHeld,.22f,.05f);

            if(!markCompleted && CoveredCount==TemplateZ.Length)
            {
                if(intake.Record(SiteMarkStep,"已沿示教模板完成上背部体表切口标记并绑定皮肤表面（5/5）"))
                {
                    markCompleted=true;
                    PulseHaptic(leftHeld,.4f,.12f);
                    RefreshDrawStatus();
                    intake.Notice("体表切口标记已完成并贴合绑定皮肤！请将标记笔放回床旁笔托后点确认。");
                }
            }
        }

        string PenStatusText()
        {
            if(!markerPen) return "未配置";
            if(markerPen.IsHeld) return markCompleted?"持笔中（请松开握持键放回床旁笔托）":"持笔中（紧贴病灶皮肤沿点线移动笔尖）";
            return markCompleted?"已放下（可点击确认完成）":"放置于左前方床旁笔托（近距握持拿取）";
        }

        void RefreshDrawStatus()
        {
            lastCoveredShown=CoveredCount;
            lastPenHeldShown=markerPen && markerPen.IsHeld;
            intake.heading.text=markCompleted?"体表部位与切口标记已达标":"持标记笔沿模板完成体表标记";
            intake.description.text="部位与触诊    上背部单发浅表肿物（已核对并触诊确认）"+
                "\n模板覆盖度    "+CoveredCount+" / "+TemplateZ.Length+" 段"+(markCompleted?"（笔迹已绑定患者皮肤坐标系）":"")+
                "\n标记笔状态    "+PenStatusText();
            SyncBoard("S09 检查病灶与部位标记",
                "部位 已核对  ·  触诊 已完成  ·  体表标记 "+CoveredCount+"/"+TemplateZ.Length,
                markCompleted?"标记已绑定患者皮肤  ·  放回标记笔后确认":"空挥与错区落笔无效");
        }

        void ChooseSiteMark(int option)
        {
            switch(CurrentSiteMark)
            {
                case SiteMarkPage.Region:
                    if(option!=0)
                    {
                        string wrong=option==1?"腰背部下方区域":"左肩外侧区域";
                        if(intake.Record(SiteMarkStep,"指认体表分区错误（误选"+wrong+"，计划为上背部）","错误"))
                            intake.Notice("部位不符    病历拟行部位为「上背部」，误选"+wrong+"不能通过。",true);
                        return;
                    }
                    if(!intake.Record(SiteMarkStep,"已核对拟手术体表区域：上背部浅表包块区")) return;
                    siteRegionConfirmed=true;
                    ShowSiteMark(SiteMarkPage.Palpate);
                    break;

                case SiteMarkPage.Palpate:
                    if(option==0)
                    {
                        if(intake.Record(SiteMarkStep,"请求指导提示上背部病灶触诊位置","求助"))
                        {
                            guidanceShown=true;
                            SetSiteVisuals(true,false);
                            intake.Nurse();
                            intake.Notice("护士    「包块位于患者上背部正中偏上青色圆环处，请用空手轻触感受边界。」");
                        }
                    }
                    else ShowSiteMark(SiteMarkPage.Region);
                    break;

                case SiteMarkPage.Draw:
                    if(option==0)
                    {
                        if(!siteRegionConfirmed || !lesionPalpated || !markCompleted)
                        {
                            if(intake.Record(SiteMarkStep,"体表标记尚未覆盖全部模板点（当前 "+CoveredCount+"/"+TemplateZ.Length+"）","提示"))
                                intake.Notice("标记未完成    请持标记笔紧贴上背部病灶皮肤划满 "+TemplateZ.Length+" 段模板（当前 "+CoveredCount+"/"+TemplateZ.Length+"）。",true);
                            return;
                        }
                        if(HandsHoldingAnything())
                        {
                            intake.Notice("请先松开握持键，将教学标记笔放回左前方床旁笔托后再确认完成。",true);
                            return;
                        }
                        if(!intake.Record(SiteMarkStep,"已核对病灶范围并完成上背部体表部位与切口标记","完成")) return;
                        SiteMarkCompleted=true;
                        if(markerPen && !markerPen.AtStand) markerPen.ReturnToStand();
                        SetSiteVisuals(false,false);
                        intake.Nurse();
                        ShowSiteMark(SiteMarkPage.Finished);
                    }
                    else if(option==1)
                    {
                        if(intake.Record(SiteMarkStep,"清除当前体表草稿笔迹并重新绘制"))
                        {
                            ClearInkData();
                            SetSiteVisuals(true,Guided || guidanceShown);
                            RefreshDrawStatus();
                            intake.Notice("已清除未定稿笔迹，请重新沿上背部病灶示教模板绘制。");
                        }
                    }
                    else
                    {
                        if(HandsHoldingAnything())
                        {
                            intake.Notice("标记笔正在手中，直接紧贴上背部病灶皮肤沿点线移动笔尖即可绘制。");
                            return;
                        }
                        if(intake.Record(SiteMarkStep,"请求护士归位教学标记笔并显示模板提示","求助"))
                        {
                            guidanceShown=true;
                            if(markerPen) markerPen.ReturnToStand();
                            SetSiteVisuals(true,true);
                            RefreshDrawStatus();
                            intake.Nurse();
                            intake.Notice("护士    「已将教学标记笔归位到您左前方的床旁笔托，并标出示教点线。」");
                        }
                    }
                    break;

                case SiteMarkPage.Finished:
                    if(option==1) { intake.rig.ReturnToHall(); return; }
                    BeginPositioning();
                    break;
            }
        }

        void ShowSiteMark(SiteMarkPage page)
        {
            CurrentSiteMark=page;
            int index=page==SiteMarkPage.Region?0:page==SiteMarkPage.Palpate?1:page==SiteMarkPage.Draw?2:3;
            intake.Layout("S09  病灶检查与部位标记",index,4,true);

            switch(page)
            {
                case SiteMarkPage.Region:
                    SetSiteVisuals(Guided,false);
                    SyncBoard("S09 检查病灶与部位标记","部位 待指认  ·  触诊 待完成  ·  体表标记 0/5","对照病历核对体表分区");
                    intake.Content("指认拟手术体表区域",
                        "病历计划    上背部  ·  单发浅表肿物（浅表脂肪瘤切除术）\n体表观察    患者俯卧，请先对照病历指认正确的体表操作区域",
                        (Guided?"选择与病历拟行部位一致的区域；错误部位不能进入标记。":"请指认本例拟手术体表区域。")+Unreviewed,
                        "上背部浅表包块区","腰背部下方区域","左肩外侧区域");
                    break;

                case SiteMarkPage.Palpate:
                    palpateHoldTime=0f;
                    SetSiteVisuals(Guided || guidanceShown,false);
                    SyncBoard("S09 检查病灶与部位标记","部位 已核对  ·  触诊 进行中  ·  体表标记 0/5","空手轻触上背部隆起处");
                    intake.Content("示意触诊识别肿物范围",
                        "操作方式    保持空手，伸手轻触患者上背部包块隆起处约 0.2 秒\n识别目标    确认单发浅表肿物位置与边界（视觉圆环与手柄震动反馈）",
                        (Guided?"直接伸出空手触碰前方患者上背部青色圆环中心即可；错区触碰无效。":"请用空手在患者体表完成病灶触诊。")+Unreviewed,
                        "请求指导提示位置","返回部位核对");
                    intake.Highlight(0);
                    break;

                case SiteMarkPage.Draw:
                    SetSiteVisuals(true,Guided || guidanceShown);
                    intake.Content("持标记笔沿模板完成体表标记",
                        "",
                        (Guided?"握持左前方笔托上的标记笔，紧贴病灶皮肤划满 5 个示教点；空挥与错区无效。":"请拿取床旁标记笔在病灶体表完成切口标记。")+Unreviewed,
                        "确认部位标记完成","清除重画","归位标记笔 / 提示");
                    RefreshDrawStatus();
                    break;

                case SiteMarkPage.Finished:
                    SetSiteVisuals(false,false);
                    SyncBoard("S09 检查病灶与部位标记","部位 已核对  ·  触诊 已完成  ·  体表标记 已绑定","下一步 S10 摆位与保护隐私");
                    intake.Content("病灶检查与体表标记完成",
                        "已核实          上背部单发浅表肿物位置与触诊边界\n已绑定          体表切口标记线（5/5，随患者体位与床高同步贴合）\n下一步          S10  摆放体位与保护隐私",
                        "可继续摆放体位与保护隐私，或返回大厅查看本轮记录（病例仍未完成）。","继续 S10 摆位与遮盖","返回大厅复盘");
                    break;
            }
        }
    }
}
