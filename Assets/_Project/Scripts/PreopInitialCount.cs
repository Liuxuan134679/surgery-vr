using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Autohand;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        sealed class CountSlot
        {
            public readonly string name;
            public readonly Transform source;
            public readonly Renderer tile;
            public readonly Vector3 target;
            public string id;
            public Grabbable item;
            public bool placed;
            public int revision=1;
            public CountSlot(string label,Transform model,Renderer pad,Vector3 at)
            { name=label; source=model; tile=pad; target=at; }
        }

        CountSlot[] ledger;
        CountSlot pending;
        Text countLabel;
        Transform outerStrip;
        bool wasHeld,quarantined,placementFailed;
        float resting;
        public int Counted { get; private set; }
        public int CountTotal=>ledger?.Length??0;
        public Grabbable CurrentItem=>pending?.item;
        public string CurrentItemId=>pending?.id;
        public Vector3 PlacementTarget=>pending.target;
        public Vector3 OutsideZone=>outerStrip.position;
        public bool ItemQuarantined=>quarantined;

        void SetUpCount()
        {
            var sources=new (string label,string path)[]{
                ("刀柄","ScalpelAssembly_SourceModels/SM_OPR_Scalpel_Handle_01"),
                ("刀片","ScalpelAssembly_SourceModels/SM_OPR_Scalpel_01"),
                ("镊子","SM_OPR_Thumb_Tissue_Forceps_01"),
                ("剪刀","SM_OPR_Surgical_Scissors_01"),
                ("持针器","SM_OPR_Needle_Holder_01"),
                ("钳子","SM_OPR_Forceps_01"),
                ("纱布","SM_OPR_Gauze"),
                ("缝针","StitchesNeedle"),
                ("注射器","Syringe_PrimitivePlaceholder")
            };
            foreach(string name in new[]{"SM_OPR_Tray_01","SM_OPR_Bottle_Medicine_01","CountBoard_StaticUI"})
            {
                var t=instrumentCartRoot.Find(name);
                if(t) t.gameObject.SetActive(false);
            }
            // 蓝盘和格位共用一个平整的碰撞面，薄刀片放下时不会沉入色块。
            var deck=countBench.root.gameObject.AddComponent<BoxCollider>();
            deck.size=new Vector3(countBench.surface.size.x,.024f,countBench.surface.size.z);
            deck.center=Vector3.forward*(deck.size.z*.5f);
            ledger=new CountSlot[sources.Length];
            for(int i=0;i<ledger.Length;i++)
            {
                var model=instrumentCartRoot.Find(sources[i].path);
                if(!model) throw new InvalidOperationException("器械台缺少 "+sources[i].path);
                model.gameObject.SetActive(false);
                var pos=new Vector3(-.29f+i%3*.17f,.006f,.335f-(i/3)*.127f);
                var tile=countBench.Shape("Slot_"+(i+1),pos,new Vector3(.155f,.012f,.116f),Navy);
                countBench.Label(tile.transform,(i+1)+" "+sources[i].label,.122f,new Vector3(0,.0068f,-.037f),90);
                ledger[i]=new CountSlot(sources[i].label,model,tile.GetComponent<Renderer>(),tile.transform.position+new Vector3(0,.024f,.014f));
            }
            var tray=countBench.Shape("NurseDelivery",new Vector3(.256f,.007f,.135f),new Vector3(.20f,.01f,.172f),Blue);
            countBench.Label(tray.transform,"待接收",.133f,new Vector3(0,.006f,-.055f),90);
            outerStrip=countBench.Shape("NonSterileZone",new Vector3(.265f,.01f,.354f),new Vector3(.18f,.012f,.091f),Red).transform;
            countBench.Label(outerStrip,"外围区",.135f,new Vector3(0,.007f,0),90);
            var board=countBench.Shape("CountReadout",new Vector3(0,.164f,.485f),new Vector3(.62f,.11f,.016f),Navy);
            countLabel=countBench.Label(board.transform,"",.59f,new Vector3(0,0,-.01f),0);
            countLabel.fontSize=17;
        }

        // 正常清点与重练复原使用同一放置规则，复原时不触发逐件递送。
        void LockCountSlot(CountSlot row)
        {
            Put(row.item,row.target,Quaternion.identity,true);
            row.item.GetComponent<BoxCollider>().enabled=false;
            row.placed=true;
            Tint(row.tile,Mint);
            Counted++;
        }

        void Offer(CountSlot row)
        {
            pending=row;
            row.id=PackId+"-"+(Counted+1).ToString("00")+"-"+row.revision;
            var home=countBench.edge+new Vector3(.256f,.044f,.15f);
            if(!row.item) row.item=countBench.Item(row.source,row.id,home);
            else
            {
                row.item.gameObject.name=row.id;
                row.item.gameObject.SetActive(true);
            }
            Put(row.item,home,Quaternion.identity);
            Tint(row.tile,Gold);
            wasHeld=placementFailed=quarantined=false;
            resting=0;
            intake.Nurse();
        }

        bool InOuterZone(Vector3 pos)
        {
            var p=pos-outerStrip.position;
            return Mathf.Abs(p.x)<.095f && Mathf.Abs(p.z)<.055f && Mathf.Abs(p.y)<.075f;
        }

        void UpdateCount()
        {
            if(!BothGloved) { UpdateGloves(); return; }
            var item=CurrentItem;
            bool held=item && (item.IsHeld() || item.beingGrabbed);
            for(int i=0;i<2;i++)
            {
                var h=Side(i);
                if(!InOuterZone(h.palmTransform.position)) continue;
                if(!intake.Record("S17","X03 "+SideName(i)+"手套接触外围区，暂停清点","异常")) return;
                gloved[i]=false;
                if(item && h.holdingObj==item) Quarantine("X03 污染手套持物");
                if(item) item.isGrabbable=false;
                ColorHand(i,Red);
                SetGloveStation(countBench);
                ShowPreparation();
                return;
            }
            if(!item || quarantined || pending.placed) return;
            if(InOuterZone(item.transform.position)) { Quarantine("X03 物品接触外围区"); return; }
            if(OffTable(item,countBench)) { Quarantine("X06 物品掉落"); return; }
            if(held) { wasHeld=true; resting=0; placementFailed=false; return; }
            if(!wasHeld || placementFailed) return;
            var delta=item.transform.position-pending.target;
            if(Mathf.Abs(delta.x)>.078f || Mathf.Abs(delta.z)>.058f || Mathf.Abs(delta.y)>.052f
                || item.body.velocity.sqrMagnitude>.01f)
            {
                resting=0;
                return;
            }
            resting+=Time.deltaTime;
            if(resting<.18f) return;
            if(!intake.Record("S17",pending.id+" "+pending.name+" 已放入 "+(Counted+1)+" 号位","清点"))
            {
                placementFailed=true;
                return;
            }
            LockCountSlot(pending);
            if(Counted<ledger.Length) Offer(ledger[Counted]);
            else pending=null;
            ShowPreparation();
        }

        void Quarantine(string reason)
        {
            if(quarantined) return;
            quarantined=true;
            var obj=CurrentItem;
            if(obj.IsHeld() || obj.beingGrabbed) obj.ForceHandsRelease();
            obj.isGrabbable=false;
            obj.gameObject.SetActive(false);
            Tint(pending.tile,Red);
            ShowCount();
            intake.Record("S17",reason+"，隔离 "+pending.id+" "+pending.name,"异常");
        }

        void ChooseCount(int option)
        {
            if(!BothGloved || HandsHoldingAnything()) { intake.Notice("请先换好手套，放下手中物品。",true); return; }
            if(CountConfirmed) { Travel(Stage.S18,()=>{}); return; }
            if(quarantined)
            {
                string newId=PackId+"-"+(Counted+1).ToString("00")+"-"+(pending.revision+1);
                if(!intake.Record("S17","隔离 "+pending.id+"，护士补发 "+newId+" "+pending.name,"纠正")) return;
                Isolate(pending);
                pending.revision++;
                Offer(pending);
                ShowCount();
                return;
            }
            if(option==1 && pending!=null)
            {
                if(!intake.Record("S17","护士收回重递 "+pending.id+"，编号与数量不变","求助")) return;
                Offer(pending);
                ShowCount();
                return;
            }
            if(pending!=null)
            {
                if(intake.Record("S17","初次数量不足，缺 "+pending.name+" 等 "+(ledger.Length-Counted)+" 件","错误"))
                    intake.Notice("缺少 "+pending.name+" 等 "+(ledger.Length-Counted)+" 件。对准金色区后松手。",true);
                return;
            }
            if(Counted!=ledger.Length || ledger.Any(slot=>!slot.placed || !slot.item || slot.item.name!=slot.id
                || !slot.item.gameObject.activeInHierarchy || Vector3.Distance(slot.item.transform.position,slot.target)>.05f)
                || ledger.Select(s=>s.id).Distinct().Count()!=ledger.Length)
            { intake.Notice("物品编号或位置与清单不符，无法确认。",true); return; }
            if(!intake.Record("S17","护士确认初次清点 "+Counted+" 件，刀柄、刀片分列。"+string.Join("、",ledger.Select(slot=>slot.id)),"完成")) return;
            CountConfirmed=true;
            intake.Nurse();
            ShowCount();
        }

        void ShowCount()
        {
            intake.Layout("S17    初次清点",3,5,true);
            string progress=Counted+" / "+ledger.Length+" 件";
            countLabel.text="初次清点  "+progress+"  |  "+(quarantined?"已隔离":pending!=null?"待放 "+pending.name:CountConfirmed?"已核对":"待确认");
            if(CountConfirmed)
                intake.Content("初次清点完成","护士    「"+progress+"，编号与清单一致。」\n刀柄和刀片已分开登记，暂不允许组装。\n下一站    床旁核对用品","请放下物品，保持站稳。","返回床旁");
            else if(quarantined)
                intake.Content("已隔离    "+pending.name,"物品编号    "+pending.id+"\n原编号作废，补发件须重新放置。\n已登记    "+progress,"掉落或接触外围区的物品需要更换。","请护士补发");
            else if(pending!=null)
                intake.Content("待接收    "+pending.name+"        "+progress,
                    "编号    "+pending.id+"\n从右侧蓝盘抓取，放入 "+(Counted+1)+" 号金色区后松手。\n红色为外围区，接触后需更换。",
                    Guided?"每次接收一件。错放可拿起重放，已登记物品锁定。":"请逐件接收并核对编号。","提交初次清点","请护士重递");
            else
                intake.Content("请与护士核对初次数量","已登记    "+progress+"\n刀柄、刀片、镊子、剪刀、持针器、钳子\n纱布、缝针、注射器    各 1 件","请核对台面及清单。","提交初次清点");
        }
    }
}
