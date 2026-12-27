using System.Linq;
using Autohand;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        public string DressingName { get; private set; }
        public bool DressingConfirmed { get; private set; }
        public bool SortedTools { get; private set; }
        public bool HandsClean { get; private set; }
        public int AftercareCount { get; private set; }
        public Vector3 AftercareTarget=>CurrentStage==Stage.S48?guide.position:
            CurrentStage==Stage.S49?dressingAnchor.TransformPoint(FixOffset+Vector3.up*.058f):TransferSlot(AftercareCount);
        public Vector3 TransferSlot(int index)=>countBench.edge+new Vector3((index-1)*.222f,.042f,.281f);

        static readonly string[] Packs={"封闭锐器盒","污染敷料袋","器械盘"};
        static readonly string[] Returns={"锐器交接","敷料回收","器械交接"};
        static readonly Vector3[] WipeOffsets={
            new Vector3(-.049f,.019f,-.025f),new Vector3(-.049f,.019f,.025f),
            new Vector3(.049f,.019f,.025f),new Vector3(.049f,.019f,-.025f)
        };
        readonly Transform[] wipeStains=new Transform[4];
        readonly Renderer[] sortPads=new Renderer[3];
        Vector3 FixOffset=>new Vector3((AftercareCount==0?0:AftercareCount==1?-1:1)*.042f,0,0);
        Vector3 PackHome=>countBench.edge+new Vector3(0,.054f,.076f);
        bool packHeld;
        int washed;
        Transform dressing;
        string DressingType=>cards[0].abnormal && cards[0].reviewed?"低敏示教敷料":"示教敷料 A";

        void StartAftercare()
        {
            AftercareCount=0;
            holdContact=outsideTime=0;
            if(CurrentStage==Stage.S48)
            {
                foreach(var dot in edgeMarks) dot.gameObject.SetActive(false);
                for(int i=0;i<wipeStains.Length;i++)
                    wipeStains[i]=Disc(operationSiteRoot,"Residue"+i,operationSiteRoot.TransformPoint(WipeOffsets[i]),
                        .018f,i<2?new Color(.52f,.14f,.13f):new Color(.64f,.35f,.13f));
                guide.SetPositionAndRotation(wipeStains[0].position+operationSiteRoot.up*.003f,operationSiteRoot.rotation);
                guide.gameObject.SetActive(true);
                ActiveTool=NewPart(6,FieldTray+Vector3.up*.04f,new Vector3(.063f,.029f,.052f));
                ActiveTool.name=PackId+"-WIPE";
                ActiveTool.transform.Find("Model").localScale=Vector3.one*.48f;
                Prop(ActiveTool.transform,"ContactPad",DressingTip,new Vector3(.032f,.026f,.028f),Color.white);
                ActiveTool.gameObject.SetActive(true);
            }
            else if(CurrentStage==Stage.S51)
            {
                foreach(var row in ledger)
                {
                    row.item.gameObject.SetActive(false);
                    row.tile.gameObject.SetActive(false);
                }
                countLabel.text="封闭交接    |    每次一件";
                for(int i=0;i<3;i++)
                {
                    var pad=Prop(countBench.root,"Transfer"+i,TransferSlot(i)-Vector3.up*.038f,new Vector3(.196f,.008f,.16f),Navy);
                    prepBench.Label(pad,Returns[i],.185f,new Vector3(0,.006f,.052f),90);
                    sortPads[i]=pad.GetComponent<Renderer>();
                }
                IssueAftercareItem();
            }
            else if(CurrentStage==Stage.S52)
            {
                SetGloveStation(prepBench);
                gloveArea.SetPositionAndRotation(hygieneStand.TransformPoint(0,1.02f,.428f),hygieneStand.rotation);
                foreach(var pad in glovePads) Tint(pad.GetComponent<Renderer>(),Gold);
            }
        }

        void IssueAftercareItem()
        {
            bool sorting=CurrentStage==Stage.S51;
            int i=AftercareCount;
            bool tape=!sorting && i>0;
            var root=new GameObject(sorting?Packs[i]:tape?"固定贴 "+i:DressingType);
            root.SetActive(false);
            root.transform.SetParent(sorting?countBench.root:fieldStand,false);
            root.transform.position=sorting?PackHome:FieldTray+Vector3.up*.04f;
            var size=sorting?new Vector3(.125f,.062f,.092f):
                tape?new Vector3(.045f,.022f,.072f):new Vector3(.095f,.028f,.105f);
            var color=sorting?(i==0?Gold:i==1?Red:Blue):Color.white;
            var part=Prop(root.transform,"Body",root.transform.position,size,color,sorting && i==1?PrimitiveType.Sphere:PrimitiveType.Cube);
            var top=part.position+Vector3.up*(size.y*.5f+.002f);
            Prop(root.transform,"Seal",top,new Vector3(size.x*.96f,.004f,sorting?.046f:.01f),sorting?Navy:Blue);
            if(sorting) prepBench.Label(root.transform,new[]{"锐器","敷料","器械"}[i],.108f,top-root.transform.position+Vector3.up*.003f,90);
            else
            {
                guide.position=dressingAnchor.TransformPoint(FixOffset+Vector3.up*(tape?.024f:.017f));
                guide.gameObject.SetActive(true);
            }
            packHeld=false;
            holdContact=outsideTime=0;
            ActiveTool=PreparationBench.Grab(root,size);
            root.SetActive(true);
        }

        void UpdateAftercare()
        {
            if(intake.Busy || movingPrep)
            {
                holdContact=0;
                armed[0]=armed[1]=false;
                return;
            }
            if(CurrentStage==Stage.S52) { UpdateHygiene(); return; }
            if(!ActiveTool || ActiveTool.beingGrabbed) return;
            var hand=Holding(ActiveTool);
            if(CurrentStage==Stage.S51)
            {
                if(hand) packHeld=true;
                else if(packHeld && !ActiveTool.IsHeld()) ReceivePack();
                return;
            }
            if(!hand)
            {
                holdContact=0;
                outsideTime=OnTray(ActiveTool)?0:outsideTime+Time.deltaTime;
                if(outsideTime>.38f && intake.Record(StepId,"器材离开床旁台，护士换回 "+ActiveTool.name,"纠正"))
                {
                    Put(ActiveTool,FieldTray+Vector3.up*.04f,Quaternion.identity);
                    outsideTime=0;
                    intake.Notice("请从床旁台重新抓取。",true);
                }
                return;
            }
            outsideTime=0;
            bool wipe=CurrentStage==Stage.S48;
            if(wipe && AftercareCount>=wipeStains.Length) return;
            var point=wipe?DressingTip:ActiveTool.transform.position;
            bool aligned=Vector3.Dot(ActiveTool.transform.up,operationSiteRoot.up)>.5f &&
                Vector3.Distance(point,AftercareTarget)<(wipe?.021f:.029f);
            if(!aligned) { holdContact=0; return; }
            holdContact+=Time.deltaTime;
            if(holdContact<.12f) return;
            holdContact=0;
            if(wipe)
            {
                if(!intake.Record("S48",ActiveTool.name+" 擦除示教残留 "+(AftercareCount+1),"清洁")) return;
                wipeStains[AftercareCount++].gameObject.SetActive(false);
                if(AftercareCount==wipeStains.Length) guide.gameObject.SetActive(false);
                else guide.position=wipeStains[AftercareCount].position+operationSiteRoot.up*.003f;
            }
            else
            {
                if(!intake.Record("S49",ActiveTool.name+" 对准贴合","放置")) return;
                ActiveTool.ForceHandsRelease();
                ActiveTool.gameObject.SetActive(false);
                ActiveTool=null;
                bool tape=AftercareCount>0;
                var kept=Prop(dressingAnchor,tape?"Tape"+AftercareCount:"Dressing",
                    dressingAnchor.TransformPoint(FixOffset+Vector3.up*(tape?.023f:.017f)),
                    tape?new Vector3(.038f,.002f,.067f):new Vector3(.089f,.009f,.10f),tape?new Color(.49f,.75f,.94f):Color.white);
                if(!tape) dressing=kept;
                if(++AftercareCount<3) IssueAftercareItem();
                else guide.gameObject.SetActive(false);
            }
            PulseHaptic(hand.left);
            ShowPost();
        }

        void ReceivePack()
        {
            packHeld=false;
            int i=AftercareCount;
            var d=ActiveTool.transform.position-TransferSlot(i);
            if(Mathf.Abs(d.x)>.095f || Mathf.Abs(d.z)>.082f || d.y<-.035f || d.y>.107f)
            {
                if(intake.Record("S51",Packs[i]+" 放错区域，退回重放","错误"))
                    intake.Notice("请重新抓取，在「"+Returns[i]+"」格内松手。",true);
                Put(ActiveTool,PackHome,Quaternion.identity);
                return;
            }
            // 仅交接封闭容器，S47 已回收或隔离的针具不再生成。
            string ids=i==0?string.Join("、",audit.Where(x=>x.place==Bin).Select(x=>x.id).Append(ledger[1].id)):
                i==1?firstGauzeId+"、"+ledger[6].id+"、"+PackId+"-WIPE":
                string.Join("、",ledger.Take(6).Where(r=>r!=ledger[1]).Select(r=>r.id));
            if(!intake.Record("S51",Packs[i]+" → "+Returns[i]+"  "+ids,"交接"))
            {
                Put(ActiveTool,PackHome,Quaternion.identity);
                return;
            }
            ActiveTool.gameObject.SetActive(false);
            ActiveTool=null;
            Tint(sortPads[i],Mint);
            intake.Nurse();
            if(++AftercareCount<3) IssueAftercareItem();
            ShowPost();
        }

        void UpdateHygiene()
        {
            if(HandsClean || washed==3 || HandsHoldingAnything()) return;
            bool removing=gloved[0] || gloved[1];
            for(int i=0;i<2;i++)
            {
                if(removing?!gloved[i]:(washed & (1<<i))!=0) continue;
                var gap=Vector3.Distance(Side(i).palmTransform.position,GloveTarget(i).position);
                if(gap>.135f) armed[i]=true;
                if(!armed[i] || gap>.095f) continue;
                if(!intake.Record("S52",SideName(i)+(removing?"脱下手套":"完成手卫生示教"),"操作")) return;
                if(removing)
                {
                    gloved[i]=false;
                    ColorHand(i,Color.white);
                }
                else washed|=1<<i;
                Tint(glovePads[i].GetComponent<Renderer>(),Mint);
                PulseHaptic(i==0);
                if(removing && !gloved[0] && !gloved[1])
                {
                    armed[0]=armed[1]=false;
                    foreach(var pad in glovePads) Tint(pad.GetComponent<Renderer>(),Blue);
                }
                ShowPost();
                return;
            }
        }

        void ChooseAftercare(int option)
        {
            if(intake.Busy || movingPrep || HandsHoldingAnything()) return;
            if(CurrentStage==Stage.S48)
            {
                if(AftercareCount<4 || !AtBedToolHome || ActiveTool.body.velocity.sqrMagnitude>.01f)
                { intake.Notice("完成四处擦拭，将纱布放回床旁台。",true); return; }
                if(!FinishStep("周边清洁与皮肤观察已确认，护士接收 "+ActiveTool.name)) return;
                ActiveTool.gameObject.SetActive(false);
                AftercareCount=0;
                CurrentStage=Stage.S49;
                IssueAftercareItem();
            }
            else if(CurrentStage==Stage.S49)
            {
                if(AftercareCount<3 || !dressing || !dressing.gameObject.activeInHierarchy)
                { intake.Notice("需先放好敷料并完成两侧固定。",true); return; }
                string plan=DressingType+"（双贴固定）";
                if(!FinishStep("已核对覆盖和固定状态 "+plan)) return;
                DressingName=plan;
                DressingConfirmed=true;
                CurrentStage=Stage.S50;
            }
            else if(CurrentStage==Stage.S51)
            {
                if(AftercareCount<3) { intake.Notice("还有容器未交接。",true); return; }
                if(!SortedTools && !FinishStep("护士接收三类容器，原锐器与隔离记录保留")) return;
                SortedTools=true;
                GoPost(Stage.S52,hygieneStand,StartAftercare);
                return;
            }
            else
            {
                if(gloved[0] || gloved[1] || washed!=3) { intake.Notice("需双手脱套并完成手卫生示教。",true); return; }
                if(!HandsClean && !FinishStep("双手脱套和简化手卫生示教已完成")) return;
                HandsClean=true;
                gloveArea.gameObject.SetActive(false);
                GoPost(Stage.S53,intake.bedsideStand,BeginRecovery);
                return;
            }
            ShowPost();
        }

        void ShowAftercare()
        {
            int n=AftercareCount;
            if(CurrentStage==Stage.S48)
                intake.Content("周边清洁    "+n+" / 4",n<4?"抓起床旁台的纱布，用白色接触面对准金环。\n擦拭四处示教残留。":"周边残留已清除，放回纱布。\n请观察并确认周围皮肤状态。","示教点仅用于本次练习。","确认皮肤检查");
            else if(CurrentStage==Stage.S49)
                intake.Content("覆盖与固定    "+n+" / 3",n==3?"敷料两侧已固定。请检查覆盖和固定状态。":
                    "抓起床旁台的"+(n==0?DressingType:"第 "+n+" 条固定贴")+"，蓝条朝外。\n对准金环，靠近后自动贴合。","每次贴好后松开握持键，再抓下一件。","确认敷料");
            else if(CurrentStage==Stage.S51)
                intake.Content("分类交接    "+n+" / 3",n==3?"护士已接收三类容器。":"抓起近侧的"+Packs[n]+"，在对应格上方松手。\n封闭容器交接，不重新取出锐器。","仅限 VR 示教，按台面文字分类。","前往手卫生位");
            else
            {
                bool removing=gloved[0] || gloved[1];
                intake.Content(removing?"双手脱套":"简化手卫生",washed==3?"双手均已完成，请回到床旁。":
                    removing?"空手分别伸入对应金色区，完成左右手脱套。":"双手先离开提示区，再分别触碰对应蓝色区。\n完成的手变为绿色提示。","VR 简化交互，操作流程待审核。","返回床旁观察");
            }
        }
    }
}
