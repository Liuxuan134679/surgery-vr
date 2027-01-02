using System;
using System.Collections;
using Autohand;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        [Header("S13–S18 备物、换手套与清点（模拟情景，待审核）")]
        public bool expiredPack, missingIndicator, damagedPack;
        public bool wrongProduct;
        public string plannedProduct="教学用品 A · 术区皮肤";
        public string suppliedProduct="教学用品 A · 术区皮肤";
        public bool requiresProductReview;

        public Grabbable Package { get; private set; }
        public Grabbable Cap { get; private set; }
        public Grabbable Mask { get; private set; }
        public bool PackTurned { get; private set; }
        public bool CapOn { get; private set; }
        public bool MaskOn { get; private set; }
        public int PackSerial { get; private set; }=1;
        public string PackId=>"PREP-CASE01-"+PackSerial.ToString("00");
        public bool BothGloved=>gloved[0] && gloved[1];
        public bool GlovesReady { get; private set; }
        public bool CountConfirmed { get; private set; }
        public bool ProductAccepted { get; private set; }
        public bool S19Ready=>ProductAccepted && CountConfirmed && BothGloved && PreparationAreaUnlocked
            && AllSignInItemsValid && ProductMatches;
        public bool InPreparation=>CurrentStage>=Stage.S13 && CurrentStage<=Stage.S18;
        public Transform GloveTarget(int side)=>glovePads[side].transform;
        public bool IsGloved(int side)=>gloved[side];

        PreparationBench prepBench, countBench;
        Transform gloveArea;
        readonly GameObject[] glovePads=new GameObject[2];
        readonly bool[] gloved=new bool[2], armed=new bool[2];
        bool packageLifted, packDropped, movingPrep, suspendedPrep;
        Stage resumeStage;
        Vector3 packageHome;
        Material prepMaterial;
        bool PackOK=>!expiredPack && !missingIndicator && !damagedPack && !packDropped;
        bool ProductMatches=>!wrongProduct && !requiresProductReview && !string.IsNullOrWhiteSpace(plannedProduct)
            && suppliedProduct==plannedProduct && cards[0].Resolved;
        string SupplyLabel=>wrongProduct?"教学用品 B · 环境表面":suppliedProduct;
        Hand Side(int i)=>i==0?intake.rig.player.handLeft:intake.rig.player.handRight;
        static string SideName(int i)=>i==0?"左手":"右手";

        void BeginPreparation()
        {
            if(!SignInCompleted || !PreparationAreaUnlocked || !AllSignInItemsValid || movingPrep) return;
            var next=resumeStage==Stage.None?Stage.S13:resumeStage;
            Travel(next,()=> {
                if(prepBench==null) SetupPreparation();
                if(next!=Stage.S13) preparedSupplyPack.SetActive(false);
                resumeStage=Stage.None;
                suspendedPrep=false;
            });
        }

        void SetupPreparation()
        {
            prepMaterial=preparedSupplyPack.transform.Find("PackIndicatorTag_"+SignInPrepPackId).GetComponent<Renderer>().sharedMaterial;
            prepBench=new PreparationBench(preparationArea,intake,prepMaterial,preparationStand);
            packageHome=prepBench.edge+new Vector3(0,.03f,.112f);
            foreach(string name in new[]{"GlovePack_PrimitivePlaceholder","GownPack_PrimitivePlaceholder"})
            {
                var obj=preparationArea.Find(name);
                if(obj) obj.gameObject.SetActive(false);
            }
            preparedSupplyPack.transform.position=packageHome;
            Package=PreparationBench.Grab(preparedSupplyPack,new Vector3(.222f,.052f,.161f));
            var tag=preparedSupplyPack.transform.Find("SterileStripe");
            var stripe=tag.GetComponent<Renderer>();
            Tint(stripe,PackOK?Mint:Red);
            var back=prepBench.Shape("BackSeal",Vector3.zero,new Vector3(.142f,.003f,.064f),Navy);
            back.transform.SetParent(preparedSupplyPack.transform,false);
            back.transform.localPosition=Vector3.down*.025f;
            prepBench.Label(back.transform,"封签",.12f,Vector3.down*.003f,-90);
        }

        void PanelPose(Transform stand,out Vector3 center,out Quaternion rot)
        {
            if(stand==intake.bedsideStand)
            {
                center=intake.bedsidePanel.position;
                rot=intake.bedsidePanel.rotation;
                return;
            }
            rot=stand.rotation;
            // 手卫生位避开水池挡板，离室位避开门板。
            center=stand.position+rot*new Vector3(0,stand==intake.hygieneStand?1.66f:1.51f,stand==intake.exitStand?1.02f:1.10f);
        }

        // 仅在淡出成功、双手为空时交接站位。记录失败留在原页面。
        void Travel(Stage next,Action arrived,bool toCart=false,Transform destination=null)
        {
            if(movingPrep || intake.Busy) return;
            if(HandsHoldingAnything()) { intake.Notice("请先放下手中物品，再切换站位。",true); return; }
            Transform stand;
            Vector3 center;
            Quaternion rot;
            if(destination) stand=destination;
            else if(next==Stage.S17 || toCart)
            {
                countBench??=new PreparationBench(instrumentCartRoot,intake,prepMaterial);
                stand=countBench.stand;
            }
            else stand=next>=Stage.S18 || next==Stage.S12?intake.bedsideStand:preparationStand;
            PanelPose(stand,out center,out rot);
            string step=next==Stage.Gloves?"S16":next.ToString();
            string place=stand==preparationStand?"备物台":stand==intake.bedsideStand?"床旁":
                stand==intake.hygieneStand?"手卫生位":stand==intake.chartStand?"病历位":stand==intake.exitStand?"离室位":"器械台";
            if(!intake.Record(step,"前往"+place,"流程")) return;
            movingPrep=true;
            StartCoroutine(FinishMove());
            IEnumerator FinishMove()
            {
                yield return intake.MoveTo(stand,center,rot,()=>{
                    CurrentStage=next;
                    if(bedsideBoard) bedsideBoard.gameObject.SetActive(stand==intake.bedsideStand);
                    if(preparationGuideBoard) preparationGuideBoard.gameObject.SetActive(next==Stage.S12);
                    arrived?.Invoke();
                    if(next==Stage.S13) Checkpoint(3);
                    if(next==Stage.S27 && atCart) Checkpoint(5);
                    if(next==Stage.S39) Checkpoint(6);
                    if(next==Stage.S48) Checkpoint(7);
                    if(InPost) ShowPost();
                    else if(InClosure) ShowClosure();
                    else if(InExcision) ShowExcision();
                    else if(InField) ShowField();
                    else if(next!=Stage.S12) ShowPreparation();
                });
                movingPrep=false;
            }
        }

        void UpdatePreparation()
        {
            if(intake.Busy || movingPrep || suspendedPrep)
            {
                armed[0]=armed[1]=false;
                resting=0;
                return;
            }
            if(!SignInCompleted || !PreparationAreaUnlocked || !AllSignInItemsValid)
            {
                SuspendPreparation();
                return;
            }
            switch(CurrentStage)
            {
                case Stage.S13:
                    if(Package.IsHeld() && !Package.beingGrabbed)
                    {
                        if(Package.transform.position.y>packageHome.y+.055f) packageLifted=true;
                        if(packageLifted && !PackTurned && Vector3.Dot(Package.transform.up,Vector3.up)<-.18f)
                        {
                            PackTurned=true;
                            ShowPreparation();
                        }
                    }
                    else if(!packDropped && OffTable(Package,prepBench))
                    {
                        packDropped=true;
                        Package.isGrabbable=false;
                        ShowPreparation();
                    }
                    break;
                case Stage.S14:
                    TryWear(Cap,true);
                    TryWear(Mask,false);
                    break;
                case Stage.Gloves:
                    UpdateGloves();
                    break;
                case Stage.S17:
                    UpdateCount();
                    break;
            }
        }

        void SuspendPreparation()
        {
            if(suspendedPrep) return;
            suspendedPrep=true;
            if(InField) RevokeTimeOut();
            resumeStage=CurrentStage;
            PreparationAreaUnlocked=SignInCompleted=false;
            if(preparationReadyBeacon) preparationReadyBeacon.SetActive(false);
            intake.Record("S12","准备阶段核查前提失效，暂停备物并返回床旁复核","异常");
            intake.Content("首次核查需要复核","当前操作暂停，已登记的记录保留。\n请放下物品，返回床旁复核。","护士确认后可继续。","返回床旁核查");
        }

        static bool OffTable(Grabbable obj,PreparationBench bench)
        {
            if(!obj || obj.IsHeld() || obj.beingGrabbed) return false;
            var pos=obj.transform.position;
            return pos.y<bench.edge.y-.06f || (pos-bench.edge).sqrMagnitude>1.65f;
        }

        void ChoosePreparation(int option)
        {
            if(movingPrep || intake.Busy) return;
            if(suspendedPrep)
            {
                Travel(Stage.S12,()=>{
                    suspendedPrep=false;
                    signInTab=signInConfirmed[0] && signInConfirmed[1] && signInConfirmed[2]?1:0;
                    SyncPreparationAreaVisuals();
                    ShowSignIn(SignInPage.Menu);
                    SyncSignInPrerequisites(true,null);
                });
                return;
            }
            if(!SignInCompleted || !PreparationAreaUnlocked || !AllSignInItemsValid) { SuspendPreparation(); return; }
            switch(CurrentStage)
            {
                case Stage.S13:
                    if(HandsHoldingAnything()) { intake.Notice("将包装放回台面再确认。",true); return; }
                    if(option==1)
                    {
                        if(PackOK) { intake.Notice("本包无异常，请翻看封签后核对。"); return; }
                        string next="PREP-CASE01-"+(PackSerial+1).ToString("00");
                        if(!intake.Record("S13","X03 退回 "+PackId+"（"+PackFault+"），护士换发 "+next,"纠正")) return;
                        PackSerial++;
                        damagedPack=expiredPack=missingIndicator=packDropped=packageLifted=PackTurned=false;
                        Put(Package,packageHome,Quaternion.identity);
                        Tint(preparedSupplyPack.transform.Find("SterileStripe").GetComponent<Renderer>(),Mint);
                        intake.Nurse();
                        ShowPreparation();
                        return;
                    }
                    if(!PackTurned || !PackOK)
                    {
                        if(intake.Record("S13",PackOK?"包装尚未翻面检查":"X03 包装异常 "+PackId+" "+PackFault,"错误"))
                            intake.Notice(PackOK?"握住备物包，抬起并翻到底面查看封签。":"包装异常，请交给护士更换并重新检查。",true);
                        return;
                    }
                    var bounds=prepBench.surface;
                    var p=Package.transform.position;
                    if(p.x<bounds.min.x || p.x>bounds.max.x || p.z<bounds.min.z || p.z>bounds.max.z
                        || p.y<bounds.max.y || p.y>bounds.max.y+.14f || Package.body.velocity.sqrMagnitude>.01f)
                    { intake.Notice("请把包装平稳放回备物台后再确认。",true); return; }
                    if(!intake.Record("S13",PackId+" 翻看并核对有效期、灭菌指示与封口，护士接收开包","完成")) return;
                    intake.Nurse();
                    preparedSupplyPack.SetActive(false);
                    CurrentStage=Stage.S14;
                    Cap=Wearable(true);
                    Mask=Wearable(false);
                    ShowPreparation();
                    break;
                case Stage.S14:
                    if(!CapOn || !MaskOn || HandsHoldingAnything())
                    { intake.Notice("请先戴好"+(!CapOn?"帽子":"")+(!MaskOn?"口罩":"")+"并放下手中物品。",true); return; }
                    if(!intake.Record("S14","帽、口罩已佩戴，确认手部检查与去饰物","完成")) return;
                    CurrentStage=Stage.Gloves;
                    SetGloveStation(prepBench);
                    ShowPreparation();
                    break;
                case Stage.Gloves:
                    if(!BothGloved) { intake.Notice("请将"+(!gloved[0]?"左手":"右手")+"伸入同侧提示区。",true); return; }
                    Travel(Stage.S17,()=>{
                        gloveArea.gameObject.SetActive(false);
                        if(ledger==null)
                        {
                            SetUpCount();
                            Offer(ledger[0]);
                        }
                    });
                    break;
                case Stage.S17:
                    ChooseCount(option);
                    break;
                case Stage.S18:
                    if(ProductAccepted)
                    {
                        if(option==0) BeginField();
                        else intake.rig.ReturnToHall();
                        return;
                    }
                    if(!BothGloved || !CountConfirmed) return;
                    if(option==1)
                    {
                        if(ProductMatches) { intake.Notice("护士    「标签与本例方案一致，请核对后接收。」"); return; }
                        if(!cards[0].Resolved || string.IsNullOrWhiteSpace(plannedProduct))
                        { intake.Notice("请先复核问询记录与病例方案。",true); return; }
                        if(!intake.Record("S18","护士复核并退换 "+SupplyLabel+"，重新提供 "+plannedProduct,"纠正")) return;
                        suppliedProduct=plannedProduct;
                        wrongProduct=requiresProductReview=false;
                        intake.Nurse();
                        ShowPreparation();
                        return;
                    }
                    if(!ProductMatches)
                    {
                        if(intake.Record("S18","标签与用途或过敏复核未通过，拒收 "+SupplyLabel,"异常"))
                            intake.Notice("无法接收，请护士复核用途和过敏记录。",true);
                        return;
                    }
                    if(!intake.Record("S18","已比对 S07 过敏问询、计划及用途，接收 "+SupplyLabel,"完成")) return;
                    ProductAccepted=true;
                    intake.Nurse();
                    ShowPreparation();
                    break;
            }
        }

        string PackFault=>(packDropped?"掉落 ":"")+(expiredPack?"过期 ":"")+(missingIndicator?"缺少指示 ":"")+(damagedPack?"破损":"");

        Grabbable Wearable(bool cap)
        {
            var item=new GameObject(cap?"PreparationCap":"PreparationMask");
            item.transform.SetParent(prepBench.root,false);
            item.transform.localPosition=new Vector3(cap?-.14f:.14f,.06f,.105f);
            var shape=prepBench.Shape("Fabric",Vector3.zero,cap?new Vector3(.16f,.082f,.13f):new Vector3(.158f,.02f,.092f),
                cap?Blue:Mint,cap?PrimitiveType.Sphere:PrimitiveType.Cube);
            shape.transform.SetParent(item.transform,false);
            if(!cap) foreach(float z in new[]{-.025f,0,.025f})
            {
                var line=prepBench.Shape("Pleat",new Vector3(0,.011f,z),new Vector3(.142f,.003f,.004f),Color.white);
                line.transform.SetParent(item.transform,false);
            }
            return PreparationBench.Grab(item,cap?new Vector3(.16f,.082f,.13f):new Vector3(.158f,.024f,.092f));
        }

        void TryWear(Grabbable obj,bool cap)
        {
            if(!obj || !obj.gameObject.activeSelf) return;
            if(OffTable(obj,prepBench))
            {
                Put(obj,prepBench.edge+new Vector3(cap?-.14f:.14f,.06f,.105f),Quaternion.identity);
                return;
            }
            var head=intake.rig.player.headCamera.transform;
            var target=head.position+Vector3.up*(cap?.105f:-.092f);
            if(!obj.IsHeld() || obj.beingGrabbed || Vector3.Distance(target,obj.transform.position)>.255f) return;
            if(!intake.Record("S14",cap?"已佩戴帽子":"已佩戴口罩")) return;
            obj.ForceHandsRelease();
            obj.gameObject.SetActive(false);
            if(cap) CapOn=true; else MaskOn=true;
            ShowPreparation();
        }

        void SetGloveStation(PreparationBench bench)
        {
            if(!gloveArea)
            {
                gloveArea=new GameObject("GloveExchange").transform;
                gloveArea.SetParent(bench.root,false);
                for(int i=0;i<2;i++)
                {
                    var pad=bench.Shape(i==0?"LeftGloveZone":"RightGloveZone",Vector3.zero,new Vector3(.18f,.006f,.18f),Blue,PrimitiveType.Cylinder);
                    pad.transform.SetParent(gloveArea,false);
                    pad.transform.localPosition=new Vector3(i==0?-.146f:.146f,0,0);
                    glovePads[i]=pad;
                    bench.Label(pad.transform,SideName(i),.136f,new Vector3(0,.008f,0),90);
                }
            }
            gloveArea.position=bench.edge+new Vector3(0,bench==prepBench?.115f:.22f,.104f);
            gloveArea.gameObject.SetActive(true);
            for(int i=0;i<2;i++)
            {
                armed[i]=false;
                Tint(glovePads[i].GetComponent<Renderer>(),gloved[i]?Mint:Blue);
            }
        }

        enum GloveState { Bare, Clean, Contaminated }

        struct BareHand
        {
            public SkinnedMeshRenderer skin;
            public Mesh mesh;
            public Material material;
            public Bounds bounds;
            public MaterialPropertyBlock properties;
        }
        readonly BareHand[] bareHands=new BareHand[2];

        void SetGlove(int i,GloveState state)
        {
            ref var original=ref bareHands[i];
            if(!original.skin)
            {
                var model=Side(i).transform.Find("Pivot/HAND/Model");
                var skin=model?model.GetComponent<SkinnedMeshRenderer>():null;
                if(!skin || !intake.gloveMesh || !intake.gloveMaterial)
                    throw new InvalidOperationException("T04 手套或手部模型未配置："+SideName(i));
                original.skin=skin;
                original.mesh=skin.sharedMesh;
                original.material=skin.sharedMaterial;
                original.bounds=skin.localBounds;
                original.properties=new MaterialPropertyBlock();
                skin.GetPropertyBlock(original.properties);
            }

            var r=original.skin;
            bool worn=state!=GloveState.Bare;
            r.sharedMesh=worn?intake.gloveMesh:original.mesh;
            r.sharedMaterial=worn?intake.gloveMaterial:original.material;
            var bounds=original.bounds;
            // 为延长的腕口留出空间，始终从裸手包围盒计算，避免补换时累计放大。
            if(worn) bounds.Expand(.12f);
            r.localBounds=bounds;
            r.SetPropertyBlock(worn || original.properties.isEmpty?null:original.properties);
            if(state==GloveState.Contaminated) Tint(r,Red);
            gloved[i]=state==GloveState.Clean;
        }

        void UpdateGloves()
        {
            for(int i=0;i<2;i++)
            {
                if(gloved[i]) continue;
                var hand=Side(i);
                var delta=hand.palmTransform.position-GloveTarget(i).position;
                if(delta.magnitude>.135f) { armed[i]=true; continue; }
                if(!armed[i] || delta.magnitude>.095f || HandsHoldingAnything()) continue;
                armed[i]=false;
                bool pair=gloved[1-i];
                string step=pair || GlovesReady?"S16":"S15";
                string message=SideName(i)+"已换无菌手套"+(GlovesReady?"（X03 更换）":pair?"，双手换好":"（VR 简化，手卫生环节省略）");
                if(!intake.Record(step,message,GlovesReady?"纠正":"完成")) return;
                SetGlove(i,GloveState.Clean);
                Tint(glovePads[i].GetComponent<Renderer>(),Mint);
                PulseHaptic(i==0);
                if(pair)
                {
                    GlovesReady=true;
                    if(InExcision)
                    {
                        gloveArea.gameObject.SetActive(false);
                        ShowExcision();
                        return;
                    }
                    if(CurrentStage==Stage.S26)
                    {
                        gloveArea.gameObject.SetActive(false);
                        gloveBoundary.gameObject.SetActive(true);
                        ShowField();
                        return;
                    }
                    if(CurrentStage==Stage.S17)
                    {
                        gloveArea.gameObject.SetActive(false);
                        if(CurrentItem && !quarantined) CurrentItem.isGrabbable=true;
                    }
                }
                ShowPreparation();
                return;
            }
        }

        void ShowPreparation()
        {
            switch(CurrentStage)
            {
                case Stage.S13:
                    intake.Layout("S13    包装检查",0,5,true);
                    intake.Content("备物包    "+PackId,
                        "有效期    "+(expiredPack?"已过期":"在有效期内")+"        灭菌指示    "+(missingIndicator?"缺失":"符合模拟标签")+
                        "\n包装    "+(packDropped?"已掉落":damagedPack?"破损":"外观完整")+"        背面封签    "+(PackTurned?"已查看":"待翻面")+
                        "\n"+(PackOK?"清单    器械、锐器与耗材":"待更换    "+PackFault),
                        packDropped?"掉落物已隔离，请更换。":Guided?"握住台前包装，抬起并翻面，放回台面后核对。":"检查包装与标签。","核对并交护士开包","退回更换");
                    if(!PackOK) intake.Highlight(1);
                    break;
                case Stage.S14:
                    intake.Layout("S14    着装准备",1,5,true);
                    intake.Content("帽子与口罩",
                        "帽子    "+(CapOn?"已戴好":"待佩戴")+"        口罩    "+(MaskOn?"已戴好":"待佩戴")+
                        "\n检查双手及腕部，确认已去除饰物。\n本轮将手卫生与干燥过程作情景省略。",
                        "用握持键拿起帽子靠近额头，口罩靠近面部。","确认手部检查，换手套");
                    break;
                case Stage.Gloves:
                case Stage.S17 when !BothGloved:
                    bool retry=CurrentStage==Stage.S17;
                    if(retry) countLabel.text="初次清点  "+Counted+" / "+CountTotal+" 件  |  待换套";
                    intake.Layout(retry?"X03    重新换套":"S15–S16    换手套",2,5,true);
                    intake.Content(BothGloved?"双手已换好":retry?"暂停清点，请补换标红的手套":"双手更换无菌手套",
                        "左手    "+(gloved[0]?"已换好":"待更换")+"        右手    "+(gloved[1]?"已换好":"待更换")+
                        "\n空手依次伸入同侧蓝圈，戴好后手套呈浅蓝色。\nVR 简化演示，手套不能替代真实手卫生。",
                        BothGloved?"护士    「器械台已就绪。」":"左右顺序不限。先将手移出提示区，再伸入。","前往器械台");
                    intake.actions[0].gameObject.SetActive(!retry && BothGloved);
                    break;
                case Stage.S17:
                    ShowCount();
                    break;
                case Stage.S18:
                    intake.Layout("S18    用品核对",4,5,true);
                    SyncBoard("S18 用品核对","初次清点已确认    "+Counted+" / "+CountTotal+" 件",ProductAccepted?"用品已接收":"请复核用途与过敏记录");
                    if(ProductAccepted)
                    {
                        intake.Content("准备与初次清点完成",
                            "护士    「本轮用品已核对并接收。」\n初次清点    "+Counted+" / "+ledger.Length+" 件      双手已换套\n下一步    S19 术区皮肤消毒",
                            "保持站位，护士将把清点过的镊子送到床旁。","继续 S19 术区准备","返回大厅复盘");
                        return;
                    }
                    string history=cards[0].abnormal?(cards[0].reviewed?"有异常，已复核":"待复核"):"未报告异常";
                    intake.Content("核对护士递入的用品",
                        "病例计划    "+plannedProduct+"\n送达标签    "+SupplyLabel+"\nS07 过敏记录    "+history+(requiresProductReview?"，本品需复核":""),
                        "请按用途及本轮问询结果核对。教学模拟，文案待审核。","核对并接收","请护士复核");
                    break;
            }
        }
    }
}
