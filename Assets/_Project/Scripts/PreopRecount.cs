using System;
using System.Collections.Generic;
using System.Linq;
using Autohand;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public enum CountFault { None, MissingGauze, MissingNeedle, DuplicateId, Unresolved }
    public enum EdgeFault { None, Gap, Tight }

    [Serializable]
    public sealed class ClosureScenario
    {
        [Tooltip("单手教学练习量。默认三针表层，开启后先做一针深层演示。")]
        public bool deepLayer;
        [Header("可选复测 · 在对应步骤前设置")]
        public CountFault beforeCount,finalCount;
        public EdgeFault edgeFault;
        [Range(1,3)] public int faultPosition=2;
        public bool Valid=>faultPosition>=1 && faultPosition<=3;
    }

    public sealed partial class PreopCheck
    {
        const string Cart="器械台",Bin="锐器盒",NurseBin="护士回收",Isolated="隔离回收",Pair="刀具停放区";
        Grabbable firstGauze;
        string firstGauzeId;
        readonly List<(string id,string name,string place)> retired=new List<(string,string,string)>();
        readonly List<(string id,string name,string place)> audit=new List<(string,string,string)>();
        readonly HashSet<string> checkedIds=new HashSet<string>();
        string firstSnapshot,finalSnapshot;
        int auditIndex;
        string discrepancy;
        bool countedBefore,finalCounted;
        CountFault SimulatedFault=>CurrentStage==Stage.S39?Plan.beforeCount:Plan.finalCount;
        bool FinalCheck=>CurrentStage==Stage.S47;
        public int AuditIndex=>auditIndex;
        public int AuditTotal=>audit.Count;
        public bool CountBlocked=>!string.IsNullOrEmpty(discrepancy);

        void Isolate(CountSlot row)=>retired.Add((row.id,row.name,Isolated));

        void BeginRecount()
        {
            if(!S39Ready || HandsHoldingAnything()) return;
            if(Plan==null || !Plan.Valid || !intake.scissorsTrainingMesh || !firstGauze)
            { intake.Notice("请检查关闭教学配置、剪刀网格和纱布记录。",true); return; }
            Travel(Stage.S39,StartAudit,true);
        }

        void StartAudit()
        {
            outerStrip.gameObject.SetActive(false);
            audit.Clear();
            for(int i=0;i<ledger.Length;i++)
            {
                var row=ledger[i];
                string place=i<2?Pair:i==6?NurseBin:i==8 || (i==7 && FinalCheck)?Bin:Cart;
                if(i==7 && FinalCheck) continue; // 首针在 S17 已登记，按实际回收记录逐枚核对。
                audit.Add((row.id,row.name,place));
            }
            audit.Add((firstGauzeId,"首块纱布",NurseBin));
            if(rinsed) audit.Add((irrigator.name,"示教冲洗器",NurseBin));
            foreach(var needle in needles) audit.Add((needle.id,"缝针",needle.assisted?Isolated:Bin));
            audit.AddRange(retired);
            audit.Add(("SITE","创腔与耗材","无遗留"));
            RestartReadback();
        }

        void RestartReadback()
        {
            auditIndex=0;
            checkedIds.Clear();
            discrepancy=null;
            foreach(var row in ledger)
            {
                row.tile.gameObject.SetActive(true);
                Tint(row.tile,Navy);
                row.item.gameObject.SetActive(audit.Any(a=>a.id==row.id && a.place==Cart));
            }
        }

        // 台账中的编号、在场的模型及回收状态分别验证。登记总件数相同也不能代替身份核对。
        string AuditProblem()
        {
            var ids=new HashSet<string>();
            foreach(var line in audit)
                if(string.IsNullOrWhiteSpace(line.id) || !ids.Add(line.id)) return "编号重复或缺失 "+line.id;
            foreach(var row in ledger)
                if(!row.placed || !row.item || row.item.name!=row.id || !ids.Contains(row.id)
                    || (row.item.gameObject.activeSelf && Vector3.Distance(row.item.transform.position,row.target)>.05f))
                    return row.name+" 编号或位置不符 "+row.id;
            if(!PairValid || Handle.gameObject.activeSelf || !HandedOver) return "刀具两件关联或停放有误";
            if(!SyringeDisposed || !Syringe || Syringe.name!=ledger[8].id || Syringe.gameObject.activeSelf) return "针具回收记录不符";
            if(!firstGauze || !gauze || firstGauze.name!=firstGauzeId || !ids.Contains(firstGauzeId) ||
                firstGauze.gameObject.activeSelf || gauze.gameObject.activeSelf || gauze.name!=ledger[6].id) return "两块纱布回收记录不符";
            if(!Forceps || Forceps.name!=ledger[2].id || Forceps.gameObject.activeSelf) return "镊子未交回";
            if(rinsed && (!irrigator || irrigator.gameObject.activeSelf || !ids.Contains(irrigator.name))) return "示教冲洗器去向不明";
            if(FinalCheck || InPost)
            {
                if(!countedBefore || string.IsNullOrEmpty(firstSnapshot) || !AllStitchesValid || inspected!=7 || currentFault!=EdgeFault.None)
                    return "创缘检查或针位未完成";
                if(!Holder || !Scissors || Holder.name!=ledger[4].id || Scissors.name!=ledger[3].id ||
                    Holder.gameObject.activeSelf || Scissors.gameObject.activeSelf) return "持针器或剪刀未交回";
                if(needles.Count==0 || !needles.Any(n=>n.id==ledger[7].id)) return "未找到初始缝针";
                foreach(var n in needles)
                    if(!n.returned || !n.model || n.model.name!=n.id || n.model.gameObject.activeSelf || !ids.Contains(n.id))
                        return "缝针去向不符 "+n.id;
            }
            switch(SimulatedFault)
            {
                case CountFault.MissingGauze:return "纱布去向缺失 "+firstGauzeId;
                case CountFault.MissingNeedle:return "缝针缺项 "+ledger[7].id;
                case CountFault.DuplicateId:return "登记编号重复 "+ledger[0].id;
                case CountFault.Unresolved:return "去向未核实，保持暂停";
            }
            return null;
        }

        void CheckAudit()
        {
            string error=AuditProblem();
            if(error==null || discrepancy!=null) return;
            if(intake.Record(StepId,"X10 "+error,"异常"))
            {
                discrepancy=error;
                if(FinalCheck) finalCounted=false;
                else countedBefore=false;
                ShowClosure();
            }
        }

        void ChooseAudit(int option)
        {
            if(CountBlocked)
            {
                if(option==1) { intake.rig.ReturnToHall(); return; }
                if(SimulatedFault==CountFault.Unresolved)
                { intake.Record(StepId,"X10 已求助，去向仍待查明","求助"); return; }
                if(!intake.Record(StepId,"护士协助核查 "+discrepancy+"，重新逐件读回","纠正")) return;
                if(FinalCheck) Plan.finalCount=CountFault.None;
                else Plan.beforeCount=CountFault.None;
                intake.Nurse();
                if(AuditProblem()!=null) { intake.Notice("实物仍不符，请保持暂停。",true); return; }
                RestartReadback();
                ShowClosure();
                return;
            }
            CheckAudit();
            if(CountBlocked || AuditProblem()!=null) return;
            if(FinalCheck && finalCounted)
            {
                if(option==1) intake.rig.ReturnToHall();
                else if(S48Ready) GoPost(Stage.S48,intake.bedsideStand,StartAftercare);
                else intake.Notice("最终清点条件已改变，请先复核。",true);
                return;
            }
            if(!FinalCheck && countedBefore)
            {
                Travel(Stage.S40,()=>{
                    foreach(var row in ledger)
                    {
                        row.item.gameObject.SetActive(false);
                        row.tile.gameObject.SetActive(false);
                    }
                    countLabel.text="关闭前清点已记录";
                    deepRequired=Plan.deepLayer;
                });
                return;
            }
            if(auditIndex<audit.Count)
            {
                var row=audit[auditIndex];
                if(option!=(auditIndex%2))
                {
                    if(intake.Record(StepId,"X10 去向读回不符 "+row.id,"错误"))
                        intake.Notice("护士    「请核对本件编号和实际去向。」",true);
                    return;
                }
                if(checkedIds.Contains(row.id) || !intake.Record(StepId,row.name+" "+row.id+" → "+row.place,"读回")) return;
                checkedIds.Add(row.id);
                intake.Nurse();
                auditIndex++;
                ShowClosure();
                return;
            }
            if(checkedIds.Count!=audit.Count || audit.Any(a=>!checkedIds.Contains(a.id))) return;
            string stamp=string.Join("、",audit.Select(r=>r.id+"="+r.place));
            if(!FinishStep((FinalCheck?"最终清点":"关闭前清点")+"一致 "+stamp)) return;
            if(FinalCheck) { finalSnapshot=stamp; finalCounted=true; }
            else { firstSnapshot=stamp; countedBefore=true; }
            ShowClosure();
        }

        void ShowAudit()
        {
            string title=FinalCheck?"最终清点":"关闭前清点";
            countLabel.text=title+"    "+auditIndex+" / "+audit.Count;
            if(CountBlocked)
            {
                intake.Content("X10    清点暂停",discrepancy+"\n与护士查找差异，解决后从头复点。","不能以总数相符替代逐件核对。","请护士核查","返回大厅复盘");
                return;
            }
            if(FinalCheck && finalCounted)
            {
                intake.Content("最终清点已确认","护士    「器械、耗材和锐器记录一致。」\n下一步 S48 清洁与观察。","空手回床旁，或保留未完成记录。","继续 S48","返回大厅复盘");
                return;
            }
            if(!FinalCheck && countedBefore)
            {
                intake.Content("关闭前清点已确认","护士    「复点一致，已保存本轮清单。」","请空手返回床旁。","继续 S40");
                return;
            }
            if(auditIndex==audit.Count)
            {
                intake.Content(title+"    全部已读回","已核实 "+(audit.Count-1)+" 件记录及创腔状态。\n请与护士共同确认本次清单。","提交前再次检查编号和去向。","共同确认");
                return;
            }
            var line=audit[auditIndex];
            foreach(var slot in ledger)
                Tint(slot.tile.GetComponent<Renderer>(),slot.id==line.id?Gold:checkedIds.Contains(slot.id)?Mint:Navy);
            string other=line.id=="SITE"?"尚有遗留":line.place==Cart?NurseBin:Cart;
            string good="读回"+line.place,bad="读回"+other;
            bool left=auditIndex%2==0;
            intake.Content(title+"    "+(auditIndex+1)+" / "+audit.Count,line.name+"    "+line.id+
                "\n护士登记    "+line.place+"\n请核对编号并点选对应去向。","错误读回不累计。",left?good:bad,left?bad:good);
        }
    }
}
