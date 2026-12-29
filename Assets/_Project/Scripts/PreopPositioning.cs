using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Autohand;
using UnityEngine;

namespace ShuQi.VR
{
    // S10 摆放体位与保护隐私（作为 PreopCheck 的分部实现）。
    // 护士配合切换预设俯卧体位（不移动头显视角，S09 笔迹与腕带随 PatientReferenceRoot 贴合移动）；
    // 玩家亲手抓取放置头部支撑垫、前臂支撑垫与下身非无菌隐私盖布（与 S21 无菌铺巾分开），再询问患者舒适度。
    public sealed partial class PreopCheck
    {
        public enum PositioningPage { Setup, Comfort, Finished }
        public PositioningPage CurrentPositioning { get; private set; }
        public bool PositioningCompleted { get; private set; }

        [Header("S10 摆位、支撑与隐私保护（可由菜单预配置或运行时自动装配）")]
        public Grabbable headSupport;
        public Grabbable limbSupport;
        public Grabbable foldedPrivacyCover;
        public PlacePoint headSupportSocket;
        public PlacePoint limbSupportSocket;
        public PlacePoint privacyCoverSocket;
        public Transform headSupportHome, limbSupportHome, coverHome;
        public GameObject lowerBodyCoverExpanded;
        public Renderer headTargetGuide, limbTargetGuide, coverTargetGuide;

        [Tooltip("勾选后模拟患者在 S10 询问舒适度时反馈前臂/肩部受压不适，需配合微调后才能继续")]
        public bool patientDiscomfort;

        [NonSerialized] public bool postureAdjusted, headSupportPlaced, limbSupportPlaced, privacyCoverPlaced, comfortConfirmed;
        [NonSerialized] public bool postureTransitioning;
        Vector3 basePatientPos;
        Quaternion basePatientRot;
        bool basePatientCaptured;
        bool positioningGuidesForced;

        const string PositioningStep="S10";
        static readonly Vector3 StowedHeadScale=new Vector3(.22f,.09f,.12f), PlacedHeadScale=new Vector3(.30f,.16f,.28f);
        static readonly Vector3 StowedLimbScale=new Vector3(.20f,.075f,.11f), PlacedLimbScale=new Vector3(.24f,.09f,.18f);
        static readonly Vector3 StowedCoverScale=new Vector3(.20f,.05f,.11f);
        static readonly Vector3 ProneSurgicalOffset=new Vector3(-.022f,.016f,.014f);
        static readonly Vector3 ProneSurgicalEuler=new Vector3(2.0f,0f,1.6f);

        public void EnsurePositioningRig(Material paleAsset=null,Material clothAsset=null,Material guideAsset=null,Material metalAsset=null,Material whiteAsset=null)
        {
            if(!basePatientCaptured && patientReferenceRoot)
            {
                basePatientPos=patientReferenceRoot.position;
                basePatientRot=patientReferenceRoot.rotation;
                basePatientCaptured=true;
            }
            if(Application.isPlaying && headSupportSocket && limbSupportSocket && privacyCoverSocket && headSupport && limbSupport && foldedPrivacyCover)
            {
                BindPositioningEvents();
                return;
            }
            EnsureSiteRig(null,guideAsset,metalAsset,whiteAsset);
            if(!patientReferenceRoot) return;
            var room=transform.parent;
            var area=room?room.Find("B_ProcedureArea"):null;
            if(!area) return;

            if(!basePatientCaptured)
            {
                basePatientPos=patientReferenceRoot.position;
                basePatientRot=patientReferenceRoot.rotation;
                basePatientCaptured=true;
            }

            var pale=paleAsset?paleAsset:RuntimeOrSharedMat("Pale",new Color(.71f,.87f,.85f));
            var cloth=clothAsset?clothAsset:RuntimeOrSharedMat("SurgicalDrape",new Color(.20f,.47f,.48f));
            var guide=guideAsset?guideAsset:RuntimeOrSharedMat("MarkerGuide",GuideAqua,true);
            var metal=metalAsset?metalAsset:RuntimeOrSharedMat("Metal",new Color(.48f,.56f,.58f));
            var white=whiteAsset?whiteAsset:RuntimeOrSharedMat("White",new Color(.94f,.97f,.96f));

            // 展开态下身隐私盖布挂入 PatientReferenceRoot，保证随体位与床高同步且不穿身；初始处于收起隐藏态
            if(!lowerBodyCoverExpanded)
            {
                var coverTr=room.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="LowerBodyCover_StaticPlaceholder");
                if(coverTr) lowerBodyCoverExpanded=coverTr.gameObject;
            }
            if(lowerBodyCoverExpanded)
            {
                if(lowerBodyCoverExpanded.transform.parent!=patientReferenceRoot)
                    lowerBodyCoverExpanded.transform.SetParent(patientReferenceRoot,true);
                if(CurrentStage<Stage.S10 || !privacyCoverPlaced)
                    lowerBodyCoverExpanded.SetActive(false);
            }

            // 床旁摆位备品台（术者右前方，腰部高度，不挡 UI 射线）
            var stand=area.Find("BedsideSupplyStand");
            if(!stand)
            {
                stand=new GameObject("BedsideSupplyStand").transform;
                stand.SetParent(area,false);
                stand.position=intake.bedsideStand.TransformPoint(.435f,0,.135f);

                var post=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                RemoveCollider(post);
                post.name="Pedestal";
                post.transform.SetParent(stand,false);
                post.transform.localPosition=new Vector3(0f,.42f,0f);
                post.transform.localScale=new Vector3(.05f,.42f,.05f);
                post.GetComponent<Renderer>().sharedMaterial=metal;

                var foot=new GameObject("SupplyStandFootprint");
                foot.transform.SetParent(stand,false);
                foot.transform.localPosition=new Vector3(0f,.06f,0f);
                foot.AddComponent<BoxCollider>().size=new Vector3(.24f,.12f,.42f);

                var top=GameObject.CreatePrimitive(PrimitiveType.Cube);
                top.name="TrayTop";
                top.transform.SetParent(stand,false);
                top.transform.localPosition=new Vector3(0f,.855f,0f);
                top.transform.localScale=new Vector3(.24f,.024f,.42f);
                top.GetComponent<Renderer>().sharedMaterial=white;
            }

            Transform EnsureHome(string homeName,Vector3 localPos)
            {
                var h=stand.Find(homeName);
                if(!h) { h=new GameObject(homeName).transform; h.SetParent(stand,false); }
                h.localPosition=localPos;
                h.localRotation=Quaternion.identity;
                return h;
            }
            headSupportHome=EnsureHome("HeadSupportHome",new Vector3(0f,.915f,.13f));
            limbSupportHome=EnsureHome("LimbSupportHome",new Vector3(0f,.906f,0f));
            coverHome=EnsureHome("CoverHome",new Vector3(0f,.895f,-.13f));

            // 三个床面目标放置点（全部挂在 PatientReferenceRoot 下，随患者体位与床高同步移动）
            PlacePoint EnsureSocket(string socketName,Vector3 worldPos,Vector3 guideScale,out Renderer guideRenderer)
            {
                var tr=patientReferenceRoot.Find(socketName);
                if(!tr)
                {
                    tr=new GameObject(socketName).transform;
                    tr.SetPositionAndRotation(worldPos,Quaternion.identity);
                    tr.SetParent(patientReferenceRoot,true);
                }
                tr.localScale=Vector3.one;
                int ignoreRay=LayerMask.NameToLayer("Ignore Raycast");
                if(ignoreRay>=0) tr.gameObject.layer=ignoreRay;
                var sc=tr.GetComponent<SphereCollider>();
                if(!sc) sc=tr.gameObject.AddComponent<SphereCollider>();
                sc.isTrigger=true;
                sc.radius=.16f;

                var pp=tr.GetComponent<PlacePoint>();
                if(!pp) pp=tr.gameObject.AddComponent<PlacePoint>();
                pp.placedOffset=tr;
                pp.placeRadius=.16f;
                pp.grabbablePlacePoint=false;
                pp.heldPlaceOnly=true;
                pp.forcePlace=true;
                pp.forceHandRelease=true;
                pp.parentOnPlace=true;
                pp.disableRigidbodyOnPlace=true;
                pp.disableGrabOnPlace=true;
                pp.disablePlacePointOnPlace=false;
                pp.makePlacedKinematic=false;
                pp.dontAllows=new List<Grabbable>();
                pp.placeNames=pp.blacklistNames=System.Array.Empty<string>();
                pp.placeLayers=LayerMask.GetMask("Grabbable");
                pp.shapeType=PlacePointShape.Sphere;

                var g=tr.Find("TargetGuide");
                if(!g)
                {
                    var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    RemoveCollider(cube);
                    cube.name="TargetGuide";
                    g=cube.transform;
                    g.SetParent(tr,false);
                }
                g.localPosition=Vector3.zero;
                g.localRotation=Quaternion.identity;
                g.localScale=guideScale;
                guideRenderer=g.GetComponent<Renderer>();
                guideRenderer.sharedMaterial=guide;
                g.gameObject.SetActive(false);
                return pp;
            }

            // HeadSupport_PrimitivePlaceholder 原位置即目标头枕位 (0.80, 0.90, 0.80)
            var existingHeadTr=room.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="HeadSupport_PrimitivePlaceholder");
            Vector3 headTargetWorld=patientReferenceRoot.Find("HeadSupportSocket")
                ? patientReferenceRoot.Find("HeadSupportSocket").position
                : (existingHeadTr && existingHeadTr.parent!=area && existingHeadTr.parent==patientReferenceRoot
                    ? existingHeadTr.position : new Vector3(.80f,.90f,.80f));

            headSupportSocket=EnsureSocket("HeadSupportSocket",headTargetWorld,new Vector3(.26f,.015f,.24f),out headTargetGuide);
            limbSupportSocket=EnsureSocket("LimbSupportSocket",new Vector3(.57f,.875f,.66f),new Vector3(.22f,.015f,.17f),out limbTargetGuide);
            privacyCoverSocket=EnsureSocket("PrivacyCoverSocket",new Vector3(.62f,.975f,.08f),new Vector3(.26f,.015f,.20f),out coverTargetGuide);

            Grabbable SetupSupplyItem(Transform itemTr,string itemName,Transform home,Vector3 stowedScale,Material mat)
            {
                if(!itemTr) itemTr=area.Find(itemName) ?? patientReferenceRoot.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==itemName);
                if(!itemTr)
                {
                    var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    cube.name=itemName;
                    itemTr=cube.transform;
                }
                itemTr.SetParent(area,false);
                itemTr.SetPositionAndRotation(home.position,home.rotation);
                itemTr.localScale=stowedScale;
                var rend=itemTr.GetComponent<Renderer>();
                if(rend && mat) rend.sharedMaterial=mat;

                var box=itemTr.GetComponent<BoxCollider>();
                if(!box) box=itemTr.gameObject.AddComponent<BoxCollider>();
                box.size=Vector3.one;
                box.enabled=true;

                var rb=itemTr.GetComponent<Rigidbody>();
                if(!rb) rb=itemTr.gameObject.AddComponent<Rigidbody>();
                rb.mass=.06f; rb.drag=.2f; rb.angularDrag=.8f;
                rb.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                rb.interpolation=RigidbodyInterpolation.Interpolate;
                rb.isKinematic=true;
                rb.useGravity=false;

                var grab=itemTr.GetComponent<Grabbable>();
                if(!grab) grab=itemTr.gameObject.AddComponent<Grabbable>();
                grab.singleHandOnly=true;
                grab.allowHeldSwapping=true;
                grab.throwPower=.25f;
                grab.makeChildrenGrabbable=true;
                grab.isGrabbable=false;
                if(grab.heldIgnoreColliders==null) grab.heldIgnoreColliders=new List<Collider>();

                int grabLayer=LayerMask.NameToLayer("Grabbable");
                if(grabLayer>=0) foreach(var t in itemTr.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=grabLayer;
                return grab;
            }

            headSupport=SetupSupplyItem(existingHeadTr,"HeadSupport_PrimitivePlaceholder",headSupportHome,StowedHeadScale,pale);
            limbSupport=SetupSupplyItem(limbSupport?limbSupport.transform:null,"LimbSupport_PrimitivePlaceholder",limbSupportHome,StowedLimbScale,pale);
            foldedPrivacyCover=SetupSupplyItem(foldedPrivacyCover?foldedPrivacyCover.transform:null,"FoldedPrivacyCover_Placeholder",coverHome,StowedCoverScale,cloth);

            // 持握放置期间忽略与患者躯干及相邻备品的刚体顶撞，松手落台面时仍有真实物理支撑
            var ignoreTargets=new List<Collider>();
            var patientMeshCol=patientReferenceRoot.GetComponentsInChildren<MeshCollider>(true).FirstOrDefault();
            if(patientMeshCol) ignoreTargets.Add(patientMeshCol);
            if(backPatch && backPatch.GetComponent<Collider>()) ignoreTargets.Add(backPatch.GetComponent<Collider>());
            var itemCols=new[]{headSupport.GetComponent<Collider>(),limbSupport.GetComponent<Collider>(),foldedPrivacyCover.GetComponent<Collider>()};
            foreach(var g in new[]{headSupport,limbSupport,foldedPrivacyCover})
            {
                foreach(var col in ignoreTargets.Concat(itemCols))
                {
                    if(col && col.gameObject!=g.gameObject && !g.heldIgnoreColliders.Contains(col))
                        g.heldIgnoreColliders.Add(col);
                }
            }

            headSupportSocket.onlyAllows=new List<Grabbable>{headSupport};
            limbSupportSocket.onlyAllows=new List<Grabbable>{limbSupport};
            privacyCoverSocket.onlyAllows=new List<Grabbable>{foldedPrivacyCover};

            BindPositioningEvents();
            headSupportSocket.enabled=false;
            limbSupportSocket.enabled=false;
            privacyCoverSocket.enabled=false;
        }

        void BindPositioningEvents()
        {
            if(headSupportSocket)
            {
                headSupportSocket.OnPlaceEvent-=OnHeadSupportPlaced;
                headSupportSocket.OnPlaceEvent+=OnHeadSupportPlaced;
            }
            if(limbSupportSocket)
            {
                limbSupportSocket.OnPlaceEvent-=OnLimbSupportPlaced;
                limbSupportSocket.OnPlaceEvent+=OnLimbSupportPlaced;
            }
            if(privacyCoverSocket)
            {
                privacyCoverSocket.OnPlaceEvent-=OnPrivacyCoverPlaced;
                privacyCoverSocket.OnPlaceEvent+=OnPrivacyCoverPlaced;
            }
        }

        void OnHeadSupportPlaced(PlacePoint point,Grabbable placed)
        {
            if(CurrentStage!=Stage.S10 || headSupportPlaced) return;
            headSupportPlaced=true;
            placed.transform.localScale=PlacedHeadScale;
            var col=placed.GetComponent<Collider>(); if(col) col.enabled=false;
            if(headTargetGuide) headTargetGuide.gameObject.SetActive(false);
            intake.Record(PositioningStep,"已放置头部支撑垫");
            RefreshPositioningSetup();
            intake.Notice("头部支撑垫已就位。请继续放置其余支撑或下身隐私盖布。");
        }

        void OnLimbSupportPlaced(PlacePoint point,Grabbable placed)
        {
            if(CurrentStage!=Stage.S10 || limbSupportPlaced) return;
            limbSupportPlaced=true;
            placed.transform.localScale=PlacedLimbScale;
            var col=placed.GetComponent<Collider>(); if(col) col.enabled=false;
            if(limbTargetGuide) limbTargetGuide.gameObject.SetActive(false);
            intake.Record(PositioningStep,"已放置前臂与肩部支撑垫");
            RefreshPositioningSetup();
            intake.Notice("前臂支撑垫已就位。请继续核对头部支撑与下身隐私盖布。");
        }

        void OnPrivacyCoverPlaced(PlacePoint point,Grabbable placed)
        {
            if(CurrentStage!=Stage.S10 || privacyCoverPlaced) return;
            privacyCoverPlaced=true;
            var rend=placed.GetComponent<Renderer>(); if(rend) rend.enabled=false;
            var col=placed.GetComponent<Collider>(); if(col) col.enabled=false;
            if(lowerBodyCoverExpanded) lowerBodyCoverExpanded.SetActive(true);
            if(coverTargetGuide) coverTargetGuide.gameObject.SetActive(false);
            intake.Record(PositioningStep,"已展开下身非无菌隐私盖布（非操作区已遮盖，上背部术区保持暴露）");
            RefreshPositioningSetup();
            intake.Notice("下身隐私盖布已展开贴合，上背部标记区清晰暴露。全部就位后可询问患者舒适度。");
        }

        static void UnlockSupply(Grabbable item,Transform home,Vector3 stowedScale)
        {
            if(!item || !home) return;
            var rend=item.GetComponent<Renderer>(); if(rend) rend.enabled=true;
            var col=item.GetComponent<Collider>(); if(col) col.enabled=true;
            item.transform.SetParent(home.parent.parent,false);
            item.transform.SetPositionAndRotation(home.position,home.rotation);
            item.transform.localScale=stowedScale;
            if(!item.body) item.body=item.GetComponent<Rigidbody>();
            item.body.isKinematic=false;
            item.body.useGravity=true;
            item.body.position=home.position;
            item.body.rotation=home.rotation;
            item.body.velocity=item.body.angularVelocity=Vector3.zero;
            item.isGrabbable=true;
            Physics.SyncTransforms();
        }

        public bool BeginPositioning()
        {
            if(!SiteMarkCompleted || CurrentStage==Stage.S10) return false;
            EnsurePositioningRig();
            postureAdjusted=headSupportPlaced=limbSupportPlaced=privacyCoverPlaced=comfortConfirmed=false;
            PositioningCompleted=false;
            postureTransitioning=false;
            positioningGuidesForced=false;
            if(lowerBodyCoverExpanded) lowerBodyCoverExpanded.SetActive(false);
            UnlockSupply(headSupport,headSupportHome,StowedHeadScale);
            UnlockSupply(limbSupport,limbSupportHome,StowedLimbScale);
            UnlockSupply(foldedPrivacyCover,coverHome,StowedCoverScale);
            intake.EnsureActions(4);
            if(!intake.Record(PositioningStep,"开始摆放俯卧体位、支撑物与下身隐私遮盖","流程")) return false;
            CurrentStage=Stage.S10;
            ShowPositioning(PositioningPage.Setup);
            return true;
        }

        bool socketsDisabled;
        void UpdatePositioning()
        {
            bool allowSockets=CurrentStage==Stage.S10 && !HallRigUI.GameplayPaused && postureAdjusted && !postureTransitioning;
            if(!allowSockets && socketsDisabled) return;
            socketsDisabled=!allowSockets;
            if(headSupportSocket) headSupportSocket.enabled=allowSockets && !headSupportPlaced;
            if(limbSupportSocket) limbSupportSocket.enabled=allowSockets && !limbSupportPlaced;
            if(privacyCoverSocket) privacyCoverSocket.enabled=allowSockets && !privacyCoverPlaced;
        }

        void RefreshPositioningGuides()
        {
            bool show=CurrentStage==Stage.S10 && postureAdjusted && (Guided || positioningGuidesForced);
            if(headTargetGuide) headTargetGuide.gameObject.SetActive(show && !headSupportPlaced);
            if(limbTargetGuide) limbTargetGuide.gameObject.SetActive(show && !limbSupportPlaced);
            if(coverTargetGuide) coverTargetGuide.gameObject.SetActive(show && !privacyCoverPlaced);
        }

        IEnumerator SwitchPronePosture()
        {
            postureTransitioning=true;
            intake.Nurse();
            intake.Notice("护士    「我来协助患者微调至上背部暴露俯卧位，请稍候...」");
            Vector3 fromPos=patientReferenceRoot.position;
            Quaternion fromRot=patientReferenceRoot.rotation;
            Vector3 toPos=basePatientPos+ProneSurgicalOffset;
            Quaternion toRot=basePatientRot*Quaternion.Euler(ProneSurgicalEuler);
            float t=0f;
            while(t<.36f)
            {
                if(!HallRigUI.GameplayPaused) t+=Time.deltaTime;
                float k=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(t/.36f));
                patientReferenceRoot.SetPositionAndRotation(Vector3.Lerp(fromPos,toPos,k),Quaternion.Slerp(fromRot,toRot,k));
                Physics.SyncTransforms();
                yield return null;
            }
            patientReferenceRoot.SetPositionAndRotation(toPos,toRot);
            Physics.SyncTransforms();
            postureTransitioning=false;
            postureAdjusted=true;
            ShowPositioning(PositioningPage.Setup);
            intake.Notice("护士    「预设俯卧位已摆好，请从右前方备品台抓取头枕、臂垫和下身盖布放好。」");
        }

        int PositioningDoneCount => (postureAdjusted?1:0)+(headSupportPlaced && limbSupportPlaced && privacyCoverPlaced?1:0)+(comfortConfirmed?1:0);

        void RefreshPositioningSetup()
        {
            if(CurrentStage!=Stage.S10 || CurrentPositioning!=PositioningPage.Setup) return;
            RefreshPositioningGuides();
            int index=postureAdjusted && headSupportPlaced && limbSupportPlaced && privacyCoverPlaced?2:postureAdjusted?1:0;
            intake.Layout("S10  摆放体位与保护隐私",index,4,true);
            intake.heading.text=headSupportPlaced && limbSupportPlaced && privacyCoverPlaced?"支撑与下身遮盖已就位":"协作摆位、支撑放置与隐私遮盖";
            intake.description.text=
                "预设体位    "+(postureAdjusted?"护士已配合调至上背部俯卧术位（标记贴合无漂移）":"待请求护士配合切换上背部俯卧术位")+
                "\n双支撑垫    头部支撑 "+(headSupportPlaced?"已放好":"待放置")+"    /    前臂支撑 "+(limbSupportPlaced?"已放好":"待放置")+
                "\n隐私遮盖    "+(privacyCoverPlaced?"下身非无菌盖布已展开（与 S21 无菌铺巾分开）":"待放置下身非无菌隐私盖布（仅遮盖非操作区）");
            SyncBoard("S10 摆放体位与保护隐私",
                "体位 "+(postureAdjusted?"已就位":"待调整")+"  ·  头枕 "+(headSupportPlaced?"已放":"待放")+"  ·  臂垫 "+(limbSupportPlaced?"已放":"待放")+"  ·  盖布 "+(privacyCoverPlaced?"已盖":"待盖"),
                "少放支撑不可继续  ·  盖布与 S21 无菌铺巾分开");
            if(postureAdjusted)
                intake.Highlight(headSupportPlaced && limbSupportPlaced && privacyCoverPlaced?0:1);
        }

        void ChoosePositioning(int option)
        {
            if(postureTransitioning) return;
            switch(CurrentPositioning)
            {
                case PositioningPage.Setup:
                    if(!postureAdjusted)
                    {
                        if(option==0)
                        {
                            if(HandsHoldingAnything())
                            {
                                intake.Notice("请先放下手中物品，待护士协助调好预设俯卧位后再放置支撑垫。",true);
                                return;
                            }
                            if(!intake.Record(PositioningStep,"请求护士配合将患者切换至上背部暴露俯卧术位")) return;
                            StartCoroutine(SwitchPronePosture());
                        }
                        else
                        {
                            if(intake.Record(PositioningStep,"尚未切换预设体位与放置支撑即尝试询问舒适度","提示"))
                                intake.Notice("缺项提示    请先请求护士配合调整预设俯卧位，并放好头部支撑、前臂支撑与下身隐私盖布。",true);
                        }
                        return;
                    }

                    if(option==0)
                    {
                        var missingSupports=new List<string>();
                        if(!headSupportPlaced) missingSupports.Add("头部支撑垫");
                        if(!limbSupportPlaced) missingSupports.Add("前臂支撑垫");
                        if(missingSupports.Count>0)
                        {
                            if(intake.Record(PositioningStep,"遗漏支撑物："+string.Join("、",missingSupports),"提示"))
                                intake.Notice("支撑遗漏    尚未放置："+string.Join("、",missingSupports)+"。请从右前方备品台抓取垫好。",true);
                            return;
                        }
                        if(!privacyCoverPlaced)
                        {
                            if(intake.Record(PositioningStep,"遗漏隐私保护：下身非无菌隐私盖布尚未放置","提示"))
                                intake.Notice("隐私未遮盖    请抓取下身隐私盖布覆盖患者非操作区域（与 S21 无菌铺巾分开）。",true);
                            return;
                        }
                        if(HandsHoldingAnything())
                        {
                            intake.Notice("请先松开手中物品，保持双手空闲后再询问患者舒适度。",true);
                            return;
                        }
                        if(!intake.Record(PositioningStep,"双支撑与下身隐私盖布均已核实，询问患者体位舒适度")) return;
                        ShowPositioning(PositioningPage.Comfort);
                    }
                    else
                    {
                        if(HandsHoldingAnything())
                        {
                            intake.Notice("备品正在手中，请将其靠近床面青色高亮放置区，到位后会自动吸附。",false);
                            return;
                        }
                        if(intake.Record(PositioningStep,"请求护士归位未放好的摆位备品并显示放置区提示","求助"))
                        {
                            positioningGuidesForced=true;
                            if(!headSupportPlaced) UnlockSupply(headSupport,headSupportHome,StowedHeadScale);
                            if(!limbSupportPlaced) UnlockSupply(limbSupport,limbSupportHome,StowedLimbScale);
                            if(!privacyCoverPlaced) UnlockSupply(foldedPrivacyCover,coverHome,StowedCoverScale);
                            RefreshPositioningGuides();
                            intake.Nurse();
                            intake.Notice("护士    「未放置的备品已整理回您右前方备品台，床面青色框即对应放置位置。」");
                        }
                    }
                    break;

                case PositioningPage.Comfort:
                    if(patientDiscomfort)
                    {
                        if(option==0)
                        {
                            if(!intake.Record(PositioningStep,"与护士配合微调前臂与肩部支撑减压，患者复述压迫感解除","纠正")) return;
                            patientDiscomfort=false;
                            intake.Nurse();
                            ShowPositioning(PositioningPage.Comfort);
                            intake.Notice("患者    「现在肩膀和手臂不顶了，呼吸很顺畅。」");
                        }
                        else
                        {
                            if(intake.Record(PositioningStep,"患者反馈受压不适时未作调整即试图继续","错误"))
                                intake.Notice("患者存在局部受压不适，严禁忽略患者反馈强行继续！请先协助微调减压。",true);
                        }
                        return;
                    }

                    if(option==0)
                    {
                        if(!postureAdjusted || !headSupportPlaced || !limbSupportPlaced || !privacyCoverPlaced)
                        {
                            ShowPositioning(PositioningPage.Setup);
                            return;
                        }
                        if(HandsHoldingAnything())
                        {
                            intake.Notice("请先放下手中物品后再完成本步。",true);
                            return;
                        }
                        if(!intake.Record(PositioningStep,"已确认俯卧术位暴露合理、双支撑与下身隐私遮盖到位且患者舒适","完成")) return;
                        comfortConfirmed=true;
                        PositioningCompleted=true;
                        intake.Nurse();
                        ShowPositioning(PositioningPage.Finished);
                    }
                    else ShowPositioning(PositioningPage.Setup);
                    break;

                case PositioningPage.Finished:
                    if(option==1) { intake.rig.ReturnToHall(); return; }
                    BeginWorkspace();
                    break;
            }
        }

        void ShowPositioning(PositioningPage page)
        {
            CurrentPositioning=page;
            if(page==PositioningPage.Setup)
            {
                if(!postureAdjusted)
                {
                    intake.Content("协作摆位、支撑放置与隐私遮盖","",
                        (Guided?"先请护士配合调整预设俯卧位，再亲手放置两件支撑垫与下身隐私盖布。":"请与护士配合完成俯卧摆位、支撑放置与隐私遮盖。")+Unreviewed,
                        "请护士配合调整俯卧位","直接询问舒适度");
                }
                else
                {
                    intake.Content("协作摆位、支撑放置与隐私遮盖","",
                        (Guided?"从右前方备品台依次抓取头枕、臂垫与下身盖布放入床面青色区；少放任一支撑均会拦截。":"请放好全部支撑物与下身隐私盖布后再询问舒适度。")+Unreviewed,
                        "询问患者舒适度","归位未放备品 / 提示");
                }
                RefreshPositioningSetup();
                return;
            }

            RefreshPositioningGuides();
            if(page==PositioningPage.Comfort)
            {
                intake.Layout("S10  摆放体位与保护隐私",2,4,true);
                SyncBoard("S10 摆放体位与保护隐私",
                    "体位 已就位  ·  头枕 已放  ·  臂垫 已放  ·  盖布 已盖",
                    patientDiscomfort?"患者反馈局部受压  ·  待微调减压":"核实舒适度与上背部暴露范围");
                if(patientDiscomfort)
                {
                    intake.Content("患者反馈局部受压不适",
                        "询问    「现在额头、胸肩和手臂垫着舒服吗？呼吸顺不顺畅？」\n患者    「前臂和肩部稍微有点顶着发紧，不太舒服。」",
                        "患者反馈受压或不适时不得强行推进，请与护士配合微调支撑减压。"+Unreviewed,
                        "请护士配合微调减压","忽略不适，直接继续");
                    intake.Notice("患者反馈受压或不适时不得强行推进，请与护士配合微调支撑减压。"+Unreviewed,true);
                }
                else
                {
                    intake.Content("询问患者舒适度与核查暴露范围",
                        "询问    「现在额头、胸肩和手臂垫着舒服吗？呼吸顺不顺畅，下身保暖够不够？」\n患者    「头和手臂垫得很稳，呼吸顺畅，下身盖着也不冷。」\n核查    上背部病灶与切口标记清晰暴露，下身非操作区已妥善遮盖",
                        (Guided?"确认患者舒适、标记贴合无漂移且暴露合规后完成本步。":"请确认患者舒适度与术区暴露结果。")+Unreviewed,
                        "确认舒适并完成摆位","返回摆位检查");
                }
                return;
            }

            if(headTargetGuide) headTargetGuide.gameObject.SetActive(false);
            if(limbTargetGuide) limbTargetGuide.gameObject.SetActive(false);
            if(coverTargetGuide) coverTargetGuide.gameObject.SetActive(false);
            intake.Layout("S10  摆放体位与保护隐私",3,4,true);
            SyncBoard("S10 摆放体位与保护隐私",
                "体位 已就位  ·  双支撑 已放好  ·  隐私盖布 已展开  ·  舒适度 已确认",
                "下一步 S11 床高与工作区核查");
            intake.Content("体位摆放与隐私保护完成",
                "已就位          俯卧术位、头部支撑垫与前臂支撑垫（标记贴合）\n已遮盖          下身非无菌隐私盖布（与 S21 无菌铺巾分开）\n已确认          患者呼吸顺畅无受压，上背部术区暴露清楚\n下一步          S11  床高与工作区核查",
                "下一步由护士调灯，请校准床高并核查工作区，或返回大厅查看本轮记录（病例仍未完成）。","继续 S11 工作区核查","返回大厅复盘");
        }
    }
}
