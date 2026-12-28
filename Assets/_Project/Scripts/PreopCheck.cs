using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ShuQi.VR
{
    // 一张术前问诊卡。文案为教学占位，待医学审核后统一替换。
    [Serializable]
    public sealed class HistoryCard
    {
        public string shortLabel, label;
        [TextArea] public string question, normalAnswer, abnormalAnswer, reviewReply;
        [Tooltip("本轮患者是否给出需要复核的异常答复（测试或病例配置用）")]
        public bool abnormal;

        // 每道题独立记录：是否已问、是否已答、是否需要复核、是否已复核、是否已确认记录
        [NonSerialized] public bool asked, answered, needsReview, reviewed, recorded;
        public bool Resolved => asked && answered && recorded && !needsReview && (!abnormal || reviewed);

        public void ResetState()
        {
            asked=answered=needsReview=reviewed=recorded=false;
        }

        public void SyncRisk()
        {
            if(!answered) { needsReview=false; return; }
            if(abnormal && !reviewed) { needsReview=true; recorded=false; }
            else needsReview=false;
        }
    }

    // 术前核查（S07 起）。复用 ProcedureIntake 的面板、按钮和会话，
    // 按钮点击由 ProcedureIntake 在交接后唯一转发到这里，步骤号显式写入。
    public sealed partial class PreopCheck : MonoBehaviour
    {
        public enum Stage { None, S07, S08, S09, S10, S11, S12, S13, S14, Gloves, S17, S18, S19, S20, S21, S22, S23, S24, S25, S26,
            S27, S28, S29, S30, S31, S32, S33, S34, S35, S36, S37, S38,
            S39, S40, S41, S42, S43, S44, S45, S46, S47,
            S48, S49, S50, S51, S52, S53, S54, S55, S56, S57, S58 }
        public enum Page { Menu, Answer, Review, Finished }
        public Stage CurrentStage { get; private set; }
        public Page Current { get; private set; }
        public bool Active => CurrentStage!=Stage.None;
        public bool Completed { get; private set; }
        public int Card { get; private set; }
        [NonSerialized] public ProcedureIntake intake;

        const string Step="S07";
        const string Unreviewed="（问答文案待医学审核）";

        [Header("墙面同步展示板（可选，自动关联 BedsideChecklist_StaticUI）")]
        public Transform bedsideBoard;

        [Header("S07 病史、用药与过敏问询（教学占位，待医学审核）")]
        public HistoryCard[] cards = DefaultCards();

        public static HistoryCard[] DefaultCards() => new[]
        {
            new HistoryCard
            {
                shortLabel="过敏史",
                label="药物与消毒品过敏",
                question="「您对局麻药、消毒水或医用胶布有过敏史吗？」",
                normalAnswer="「没有，平时涂消毒水、贴胶布和用药都没有过过敏。」",
                abnormalAnswer="「药倒不过敏，但以前贴普通胶布皮肤起过一片红疹。」",
                reviewReply="指导医师    「已记录胶布接触反应，术后改用低敏敷料固定；皮肤消毒用品按原方案核对。」",
            },
            new HistoryCard
            {
                shortLabel="用药史",
                label="当前用药与出血相关情况",
                question="「您近期有在吃抗凝药、阿司匹林或其他长期药物吗？」",
                normalAnswer="「没有，近期没有服用抗凝药或其他长期药物。」",
                abnormalAnswer="「前阵子家里人提醒，我自己在吃小剂量阿司匹林，今天还没停。」",
                reviewReply="指导医师    「已评估用药与出血风险（初学者切勿自行嘱患者停药），本例按审核方案继续并加强术中止血观察。」",
            },
            new HistoryCard
            {
                shortLabel="既往史",
                label="既往局麻反应与相关病史",
                question="「以前打局部麻药有没有心慌头晕？有没有其他慢性病史？」",
                normalAnswer="「以前拔牙打过局麻，过程很顺利，也没有高血压、糖尿病这些病史。」",
                abnormalAnswer="「上次拔牙打麻药后紧张得心慌、头晕了一阵，歇会儿才缓过来。」",
                reviewReply="指导医师    「已复核既往反应，考虑紧张相关反应。术中保持沟通观察，若出现明显不适立即暂停求助。」",
            },
        };

        bool Guided => intake.Guided;
        HistoryCard Selected => cards[Card];

        void Awake()
        {
            if(!intake) intake=GetComponent<ProcedureIntake>();
            EnsureSiteRig();
            EnsurePositioningRig();
            EnsureWorkspaceRig();
            EnsureSignInRig();
        }

        void Update()
        {
            if(CurrentStage==Stage.S09) UpdateSiteMark();
            UpdatePositioning();
            if(CurrentStage==Stage.S11) UpdateWorkspace();
            if(CurrentStage==Stage.S12) UpdateSignIn();
            if(InPreparation) UpdatePreparation();
            if(InField) UpdateField();
            else if(InExcision) UpdateExcision();
            else if(InClosure) UpdateClosure();
            else if(InPost) UpdatePost();
        }

        void SyncAll()
        {
            if(cards==null || cards.Length==0) cards=DefaultCards();
            foreach(var c in cards) c.SyncRisk();
        }

        public void SyncBoard(string title,string context,string footer)
        {
            if(!bedsideBoard && transform.parent) bedsideBoard=transform.parent.Find("BedsideChecklist_StaticUI");
            if(!bedsideBoard) return;
            var canvas=bedsideBoard.Find("Canvas");
            if(!canvas) return;
            void Set(string child,string val) { var t=canvas.Find(child)?.GetComponent<Text>(); if(t) t.text=val; }
            Set("Title",title);
            Set("Context",context);
            Set("Footer",footer);
        }

        public bool Begin()
        {
            if(Active || Completed) return false;
            if(cards==null || cards.Length==0) cards=DefaultCards();
            foreach(var c in cards) c.ResetState();
            intake.EnsureActions(Mathf.Max(4,cards.Length+1));
            if(!intake.Record(Step,"开始病史、用药与过敏问询","流程")) return false;
            CurrentStage=Stage.S07;
            Show(Page.Menu);
            Checkpoint(2);
            return true;
        }

        public void Choose(int option)
        {
            if(!Active) return;
            if(InPreparation || suspendedPrep) { ChoosePreparation(option); return; }
            if(InField) { ChooseField(option); return; }
            if(InExcision) { ChooseExcision(option); return; }
            if(InClosure) { ChooseClosure(option); return; }
            if(InPost) { ChoosePost(option); return; }
            if(CurrentStage==Stage.S08) { ChooseConsent(option); return; }
            if(CurrentStage==Stage.S09) { ChooseSiteMark(option); return; }
            if(CurrentStage==Stage.S10) { ChoosePositioning(option); return; }
            if(CurrentStage==Stage.S11) { ChooseWorkspace(option); return; }
            if(CurrentStage==Stage.S12) { ChooseSignIn(option); return; }
            SyncAll();
            switch(Current)
            {
                case Page.Menu:
                {
                    if(option<cards.Length)
                    {
                        var target=cards[option];
                        string action=target.asked?"复查":"询问";
                        if(!intake.Record(Step,action+target.label)) return;
                        Card=option;
                        target.asked=target.answered=true;
                        target.SyncRisk();
                        Show(Page.Answer);
                        return;
                    }
                    var unasked=cards.Where(c=>!c.asked || !c.answered).Select(c=>c.label).ToArray();
                    if(unasked.Length>0)
                    {
                        if(intake.Record(Step,"漏项：尚未询问 "+string.Join("、",unasked),"提示"))
                            intake.Notice("漏项    尚未询问："+string.Join("、",unasked)+"。请补问并记录。",true);
                        return;
                    }
                    var risky=cards.Where(c=>c.needsReview || (c.abnormal && !c.reviewed)).Select(c=>c.label).ToArray();
                    if(risky.Length>0)
                    {
                        if(intake.Record(Step,"未处理的异常答复阻断推进："+string.Join("、",risky),"错误"))
                            intake.Notice("未处理异常    需请求指导复核："+string.Join("、",risky)+"。",true);
                        return;
                    }
                    var unrecorded=cards.Where(c=>!c.recorded).Select(c=>c.label).ToArray();
                    if(unrecorded.Length>0)
                    {
                        if(intake.Record(Step,"尚未记录问询结果："+string.Join("、",unrecorded),"提示"))
                            intake.Notice("待记录    请进入对应项目确认记录："+string.Join("、",unrecorded)+"。",true);
                        return;
                    }
                    if(!intake.Record(Step,"病史、用药与过敏三项问询已完成并核实","完成")) return;
                    Completed=true; intake.Nurse(); Show(Page.Finished);
                    break;
                }
                case Page.Answer:
                    if(option==0)
                    {
                        if(Selected.abnormal && !Selected.reviewed)
                        {
                            Selected.needsReview=true; Selected.recorded=false;
                            if(intake.Record(Step,"异常答复未经复核即记为无异常 · "+Selected.label,"错误"))
                                intake.Notice("答复存在风险疑点，初学者不得自行忽略或嘱停药，请请求指导复核。",true);
                            return;
                        }
                        if(!Selected.recorded && !intake.Record(Step,"已记录："+Selected.label+" 无异常")) return;
                        Selected.recorded=true; Selected.needsReview=false;
                        Show(Page.Menu);
                    }
                    else if(option==1)
                    {
                        if(!intake.Record(Step,Selected.label+" 请求指导复核","求助")) return;
                        intake.Nurse(); Show(Page.Review);
                    }
                    else
                    {
                        Show(Page.Menu);
                    }
                    break;
                case Page.Review:
                    if(!intake.Record(Step,Selected.label+(Selected.abnormal?" 异常答复已按复核意见记录":" 经复核无异常，已记录"),Selected.abnormal?"纠正":"操作")) return;
                    Selected.reviewed=Selected.recorded=true;
                    Selected.needsReview=false;
                    Show(Page.Menu);
                    break;
                case Page.Finished:
                    if(option==1) { intake.rig.ReturnToHall(); return; }
                    BeginConsent();
                    break;
            }
        }

        static string CardTag(HistoryCard c)
        {
            string name=string.IsNullOrWhiteSpace(c.shortLabel)?c.label:c.shortLabel;
            if(!c.asked || !c.answered) return "询问："+name;
            if(c.needsReview) return "待复核："+name;
            if(!c.recorded) return "待记录："+name;
            return "已核实："+name;
        }

        string Status()
        {
            return string.Join("\n",cards.Select(c=>
            {
                string state=!c.asked || !c.answered?"未询问          ":
                    c.needsReview?"已答·待复核    ":
                    !c.recorded?"已答·待记录    ":"已核实          ";
                string suffix=!c.recorded?"":c.reviewed?(c.abnormal?"（异常已复核）":"（已复核）"):"（无异常）";
                return state+c.label+suffix;
            }));
        }

        void Show(Page page)
        {
            SyncAll();
            Current=page;
            int total=cards.Length+1;
            int resolved=cards.Count(c=>c.Resolved);
            int index=page==Page.Finished?cards.Length:Mathf.Min(resolved,cards.Length-1);
            intake.Layout("S07  病史、用药与过敏",index,total,true);
            SyncBoard("S07 病史、用药与过敏",
                string.Join("  ·  ",cards.Select(CardTag)),
                page==Page.Finished?"S07 已核实  ·  下一步 S08 知情同意":"床旁术前核查  ·  LIP-UB-01");
            switch(page)
            {
                case Page.Menu:
                {
                    var labels=cards.Select(CardTag).Concat(new[]{"完成问询"}).ToArray();
                    string hint=Guided?"逐项询问过敏、用药与既往病史；有疑点交指导复核，全部核实后点完成。":"请逐项完成病史、用药与过敏问询。";
                    intake.Content(resolved==cards.Length?"三项问询记录已齐全":"询问病史、用药与过敏",Status(),hint,labels);
                    int focus=Array.FindIndex(cards,c=>!c.Resolved);
                    intake.Highlight(focus>=0?focus:cards.Length);
                    break;
                }
                case Page.Answer:
                    intake.Content("患者回答    /    "+Selected.label,
                        "提问    "+Selected.question+"\n患者    "+(Selected.abnormal?Selected.abnormalAnswer:Selected.normalAnswer),
                        (Guided?"疑点须交指导医师复核，不由初学者自行停药或忽略。":"请判断直接记录还是请求复核。")+Unreviewed,
                        "无异常，记录","有疑点，请求复核","返回问询清单");
                    if(Selected.needsReview && Guided) intake.Highlight(1);
                    break;
                case Page.Review:
                    intake.Content("指导复核    /    "+Selected.label,
                        Selected.abnormal?Selected.reviewReply:"护士    「已复查，这项回答没有需要额外处理的情况。」",
                        "按复核意见记录后返回问询清单，已记录的其他项目会保留。"+Unreviewed,"按复核意见记录");
                    break;
                case Page.Finished:
                    intake.Content("病史、用药与过敏问询完成",Status()+"\n下一步    S08  说明手术并确认知情同意",
                        "可继续知情同意核实，或返回大厅查看本轮记录（病例仍未完成）。","继续 S08 知情同意","返回大厅复盘");
                    break;
            }
        }
    }
}
