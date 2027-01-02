using System.Collections.Generic;
using Autohand;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        public Grabbable Handle { get; private set; }
        public Grabbable Blade { get; private set; }
        public PlacePoint BladeSocket { get; private set; }
        public bool LockedBlade=>BladeSocket && Blade && BladeSocket.placedObject==Blade;
        public bool HandedOver { get; private set; }
        public Vector3 EdgeTip=>Blade.transform.TransformPoint(-.024f,0,0);
        public Vector3 ExchangePoint=>handoffTray.position+Vector3.up*.046f;
        bool atCart,assembledLogged,pairChecked,pairOnTray;
        Transform sheath,seat,exchangeMark;
        Vector3 trayHome;
        string PairId=>ledger[0].id+" + "+ledger[1].id;
        bool PairValid=>LockedBlade && Handle.name==ledger[0].id && Blade.name==ledger[1].id;
        bool AssemblyReady=>PairValid && pairChecked && HandedOver && !atCart;
        Vector3 HandleHome=>countBench.edge+new Vector3(-.155f,.039f,.235f);
        Vector3 BladeHome=>countBench.edge+new Vector3(-.15f,.035f,.079f);

        public static bool ValidStages(GameObject stages)
        {
            if(!stages) return false;
            var root=stages.transform;
            var cut=root.Find("Incision");
            var ties=root.Find("Exposed/Attachments");
            return cut && cut.childCount==5 && ties && ties.childCount==4 && root.Find("Specimen");
        }

        void BeginExcision()
        {
            if(!S27Ready || !SignInCompleted || HandsHoldingAnything()) return;
            var station=handoffTableRoot.parent.Find("NurseAndSpecimenStation");
            if(!ValidStages(intake.excisionStages) || !intake.contactRing || intake.excision==null || !handoffTray || !station ||
                !station.Find("SpecimenContainer_PrimitivePlaceholder") || !station.Find("SpecimenLid") ||
                !station.Find("SpecimenLabel_PrimitivePlaceholder"))
            { intake.Notice("请先检查示教预制体、交接盘与护士封装台。",true); return; }
            Travel(Stage.S27,SetupPairStation,true);
        }

        void SetupPairStation()
        {
            var station=handoffTableRoot.parent.Find("NurseAndSpecimenStation");
            specimenJar=station.Find("SpecimenContainer_PrimitivePlaceholder");
            specimenLid=station.Find("SpecimenLid");
            specimenLabel=station.Find("SpecimenLabel_PrimitivePlaceholder");
            gloveBoundary.gameObject.SetActive(false);
            foreach(var slot in ledger)
            {
                slot.tile.gameObject.SetActive(false);
                slot.item.gameObject.SetActive(false);
            }
            countBench.root.Find("NurseDelivery").gameObject.SetActive(false);
            var surface=handoffTableRoot.Find("SM_OPR_Table_03/HandoffTableSurface").GetComponent<BoxCollider>().bounds;
            trayHome=new Vector3(surface.max.x-.165f,handoffTray.position.y,surface.max.z-.12f);
            exchangeMark=Disc(handoffTray,"HandoffTarget",ExchangePoint,.125f,Blue,"交接");
            PreparePair();
        }

        Grabbable NewPart(int index,Vector3 home,Vector3 extent)
        {
            // S17 使用缩略图。此处只取原尺寸 LOD0，避免叠加各级网格及静态碰撞。
            var source=ledger[index].source.GetComponentInChildren<MeshFilter>(true);
            var root=new GameObject(ledger[index].id);
            root.SetActive(false);
            root.transform.SetParent(countBench.root,false);
            root.transform.position=home;
            var model=new GameObject("Model");
            model.transform.SetParent(root.transform,false);
            model.transform.localPosition=-source.sharedMesh.bounds.center;
            model.AddComponent<MeshFilter>().sharedMesh=source.sharedMesh;
            model.AddComponent<MeshRenderer>().sharedMaterials=source.GetComponent<MeshRenderer>().sharedMaterials;
            return PreparationBench.Grab(root,extent);
        }

        void PreparePair()
        {
            atCart=true;
            pairChecked=pairOnTray=assembledLogged=HandedOver=false;
            handoffTray.position=countBench.edge+new Vector3(.165f,.004f,.132f);
            exchangeMark.gameObject.SetActive(true);
            countLabel.text="左侧组装    |    核对后放入蓝色交接盘";
            Handle=NewPart(0,HandleHome,new Vector3(.104f,.021f,.026f));
            Blade=NewPart(1,BladeHome,new Vector3(.046f,.017f,.022f));
            Handle.heldIgnoreColliders.Add(Blade.GetComponent<BoxCollider>());
            Blade.heldIgnoreColliders.Add(Handle.GetComponent<BoxCollider>());
            sheath=Prop(Blade.transform,"TeachingGuard",BladeHome,new Vector3(.053f,.009f,.019f),Blue);
            var anchor=new GameObject("BladeSocket").transform;
            anchor.SetParent(Handle.transform,false);
            // 此处是操作室独立刀片的网格中心，局部原点与大厅中的刀片变体不同。
            anchor.localPosition=new Vector3(-.061f,0,0);
            seat=Disc(Handle.transform,"Mount",anchor.position+Vector3.up*.01f,.033f,Gold);
            BladeSocket=anchor.gameObject.AddComponent<PlacePoint>();
            BladeSocket.placedOffset=anchor;
            BladeSocket.placeRadius=.027f;
            // 从台面上方接近时给握住保护套的手指留出空间，刀片仍锁在原接口。
            BladeSocket.shapeOffset=Vector3.up*.022f;
            BladeSocket.grabbablePlacePoint=BladeSocket.makePlacedKinematic=false;
            BladeSocket.heldPlaceOnly=BladeSocket.forcePlace=BladeSocket.forceHandRelease=true;
            BladeSocket.parentOnPlace=BladeSocket.disableRigidbodyOnPlace=BladeSocket.disableGrabOnPlace=true;
            BladeSocket.onlyAllows=new List<Grabbable>{Blade};
            BladeSocket.dontAllows=new List<Grabbable>();
            BladeSocket.placeNames=BladeSocket.blacklistNames=System.Array.Empty<string>();
            BladeSocket.placeLayers=LayerMask.GetMask("Grabbable");
            Blade.gameObject.SetActive(true);
            Handle.gameObject.SetActive(true);
            ActiveTool=Handle;
        }

        bool InExchange(Vector3 p)
        {
            var d=p-ExchangePoint;
            return Mathf.Abs(d.x)<.122f && Mathf.Abs(d.z)<.083f && d.y>-.052f && d.y<.092f;
        }

        void UpdateAssembly()
        {
            if(!atCart)
            {
                if(!AssemblyReady || !Holding(Handle)) return;
                if(!intake.Record("S27","交接后重新握柄，已启用示教刃口 "+PairId,patch?"更换复核":"完成")) return;
                intake.Nurse();
                sheath.gameObject.SetActive(false);
                SetExcisionStep(Stage.S28);
                return;
            }
            if(!LockedBlade) return;
            if(!assembledLogged)
            {
                if(!intake.Record("S27","刀片吸附并锁定 "+PairId,"装配")) return;
                assembledLogged=true;
                seat.gameObject.SetActive(false);
                ShowExcision();
            }
            if(!pairChecked || pairOnTray || Handle.IsHeld() || Handle.beingGrabbed) return;
            if(!InExchange(Handle.transform.position) || Handle.body.velocity.sqrMagnitude>.01f)
            { resting=0; return; }
            resting+=Time.deltaTime;
            if(resting<.16f || !intake.Record("S27","E 盘放稳 "+PairId,"交接")) return;
            pairOnTray=true;
            Put(Handle,ExchangePoint+Vector3.up*.016f,Quaternion.identity,true);
            ShowExcision();
        }

        void ChooseAssembly()
        {
            if(!atCart) { intake.Notice("护士已交还，请重新握住刀柄。"); return; }
            if(!assembledLogged || !PairValid)
            { intake.Notice("先抓蓝色保护套，将刀片对准刀柄金色接口。",true); return; }
            if(!pairChecked)
            {
                if(InExchange(Handle.transform.position))
                { intake.Notice("尚未核对，请先将手术刀放回左侧台面。",true); return; }
                if(!intake.Record("S27","核对已锁定的刀柄与刀片 "+PairId,"读回")) return;
                pairChecked=true;
                resting=0;
                ShowExcision();
                return;
            }
            if(!pairOnTray || !InExchange(Handle.transform.position))
            { intake.Notice("请将刀放入蓝色交接盘，松手并等待放稳。",true); return; }
            if(!intake.Record("S27","护士确认交接 "+PairId,"交接")) return;
            intake.Nurse();
            Travel(Stage.S27,()=>{
                handoffTray.position=trayHome;
                exchangeMark.gameObject.SetActive(false);
                countLabel.text="刀具已交接    |    保留初次清单";
                atCart=false;
                HandedOver=true;
                Put(Handle,FieldTray+Vector3.up*.042f,Quaternion.identity);
            });
        }

        void ShowAssembly()
        {
            if(!atCart)
                intake.Content("请重新握柄","护士    「已核对，刀柄在床旁台。」\n"+PairId,"握柄后按顺序接触标记点。","查看提示");
            else if(!assembledLogged || !pairChecked)
                intake.Content(assembledLogged?"核对两件编号和锁定状态":"组装教学手术刀",
                    "刀柄    "+ledger[0].id+"\n刀片    "+ledger[1].id+"\n"+(assembledLogged?"已锁定，请放回左侧台面核对。":"抓取蓝色保护套，靠近刀柄金色接口。"),
                    "仅供 VR 教学，保留两个部件编号。","核对组装");
            else
                intake.Content(pairOnTray?"已放稳，等待护士接收":"交接前刃口保持锁定",
                    "用握持键拿起刀柄，放入右侧蓝圈后松开。\n护士接收后，空手返回床旁。","拿在手中经过交接盘不计入。","请护士交接");
        }
    }
}
