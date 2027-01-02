using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using static ShuQi.VR.ProcedureCheckpoint;

namespace ShuQi.VR
{
    public sealed partial class LearningHallController
    {
        static readonly Color Selected=new Color32(8,121,122,255),Dark=new Color32(26,58,73,255),
            LightBlue=new Color32(146,230,220,255),GoldText=new Color32(255,201,96,255);
        readonly Button[] tabs=new Button[4],batches=new Button[8];
        readonly GameObject[] bodies=new GameObject[4];
        int reviewTab,chosenBatch;
        GameObject reviewHeader;
        Button up,down,back,beginBatch;
        Text restoreHint;
        TrainingRecord SelectedRecord=>HallRecords.Records.Count==0?null:HallRecords.Records[reportIndex];
        string RecordNumber=>"记录 "+(reportIndex+1)+" / "+HallRecords.Records.Count;
        static string Scope(TrainingRecord r)=>r.practiceBatch==0?"    完整病例":"    独立重练 · 第 "+r.practiceBatch+" 批";

        RectTransform Box(Transform parent,string name,float x,float y,float width,float height)
        {
            var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent,false);
            r.anchoredPosition=new Vector2(x,y);
            r.sizeDelta=new Vector2(width,height);
            return r;
        }

        Text Label(Transform parent,string name,float x,float y,float width,float height,int size,string value="",bool left=false)
        {
            var txt=Box(parent,name,x,y,width,height).gameObject.AddComponent<Text>();
            txt.font=detailText.font;
            txt.color=detailText.color;
            txt.fontSize=size;
            txt.raycastTarget=false;
            txt.supportRichText=false;
            txt.alignment=left?TextAnchor.MiddleLeft:TextAnchor.MiddleCenter;
            txt.text=value;
            return txt;
        }

        Button ActionButton(Transform parent,string key,string caption,float x,float y,float width,UnityAction action,float height=86)
        {
            var button=Instantiate(up,parent,false);
            button.name=key;
            buttons[key]=button;
            var rect=(RectTransform)button.transform;
            rect.anchoredPosition=new Vector2(x,y);
            rect.sizeDelta=new Vector2(width,height);
            button.onClick=new UnityEngine.UI.Button.ButtonClickedEvent();
            button.onClick.AddListener(action);
            var label=button.GetComponentInChildren<Text>(true);
            label.rectTransform.sizeDelta=rect.sizeDelta-new Vector2(16,6);
            label.fontSize=36;
            label.text=caption;
            return button;
        }

        void BuildReview()
        {
            up=Button("ScrollUp"); down=Button("ScrollDown"); back=Button("DetailBack");
            var detail=detailPage.transform;
            reviewHeader=Box(detail,"ReviewTabs",0,0,0,0).gameObject;
            string[] names={"事件轴","步骤回看","分段重练","训练总结"};
            bodies[0]=detailScroll.viewport.gameObject;
            for(int i=0;i<4;i++)
            {
                int page=i;
                tabs[i]=ActionButton(reviewHeader.transform,"ReviewTab"+i,names[i],-160+335*i,440,310,()=>SetReviewTab(page),108);
                if(i!=0) bodies[i]=Box(detail,"ReviewBody"+i,0,0,0,0).gameObject;
            }
            BuildReplay(bodies[1].transform);
            BuildBatches(bodies[2].transform);
            BuildSummary(bodies[3].transform);
            CloseReview();
        }

        void CloseReview()
        {
            ClearMedia();
            reviewHeader.SetActive(false);
            detailTitle.rectTransform.anchoredPosition=new Vector2(0,440);
            detailTitle.rectTransform.sizeDelta=new Vector2(2020,90);
            detailTitle.fontSize=54;
            for(int i=0;i<4;i++) bodies[i].SetActive(i==0);
            up.gameObject.SetActive(true); down.gameObject.SetActive(true); back.gameObject.SetActive(true);
        }

        void SetReviewTab(int tab,bool reset=false)
        {
            var r=SelectedRecord;
            bool data=r!=null;
            bool playable=data && r.events.Any(e=>Number(e.step)>0);
            if(!data || (tab==1 && !playable)) tab=0;
            reviewTab=tab;
            reviewHeader.SetActive(true);
            detailTitle.rectTransform.anchoredPosition=new Vector2(-671,440);
            detailTitle.rectTransform.sizeDelta=new Vector2(654,90);
            detailTitle.fontSize=41;
            detailTitle.text=(tab<2?"S60":tab==2?"S61":"S62")+"    "+(data?RecordNumber:"本地记录");
            for(int i=0;i<4;i++)
            {
                tabs[i].interactable=data && (i!=1 || playable);
                tabs[i].image.color=i==tab?Selected:Dark;
                bodies[i].SetActive(i==tab);
            }
            up.gameObject.SetActive(tab==0); down.gameObject.SetActive(tab==0);
            back.gameObject.SetActive(tab!=3);
            reviewActions.SetActive(tab!=3);
            Button("PreviousReport").interactable=reportIndex>0;
            Button("NextReport").interactable=reportIndex+1<HallRecords.Records.Count;
            ClearMedia();
            if(reset) { chosenBatch=0; eventIndex=-1; }
            if(tab==0) RenderTimeline();
            if(tab==1) OpenReplay(r);
            if(tab==2) RenderBatches(r);
            if(tab==3) RenderSummary(r);
        }

        void BuildBatches(Transform panel)
        {
            Label(panel,"Instruction",0,306,1960,85,40,"选择已到达的阶段    /    按原模式从该阶段起点重练").color=LightBlue;
            for(int i=1;i<=7;i++)
            {
                int b=i;
                string caption="0"+i+"   "+Titles[i]+"\n"+Code(Starts[i])+"–"+Code(Starts[i+1]-1);
                batches[i]=ActionButton(panel,"Batch"+i,caption,-738+492*((i-1)%4),165-154*((i-1)/4),464,()=>{
                    chosenBatch=b; RenderBatches(SelectedRecord);
                },132);
            }
            var source=ActionButton(panel,"SourceCase","查看原病例",738,11,464,()=>{
                var index=HallRecords.Records.FindIndex(x=>x.id==SelectedRecord.parentId);
                if(index>=0) { reportIndex=index; RenderReview(); }
            },132);
            source.image.color=Selected;
            restoreHint=Label(panel,"PracticeScope",-237,-174,1450,174,34,"",true);
            beginBatch=ActionButton(panel,"BeginBatch","确认重练",741,-174,462,BeginPractice,108);
            beginBatch.image.color=Selected;
        }
        void RenderBatches(TrainingRecord r)
        {
            int available=0;
            for(int i=1;i<=7;i++)
            {
                bool ok=ProcedureCheckpoint.Find(r,i)!=null;
                if(ok) available++;
                batches[i].interactable=ok;
                batches[i].image.color=i==chosenBatch?Selected:Dark;
                batches[i].GetComponentInChildren<Text>().color=ok?Color.white:new Color(.53f,.65f,.70f);
            }
            Button("SourceCase").interactable=r.practiceBatch>0 && HallRecords.Records.Exists(x=>x.id==r.parentId);
            var point=ProcedureCheckpoint.Find(r,chosenBatch);
            beginBatch.interactable=point!=null;
            restoreHint.text=r.practiceBatch>0?"这是独立重练记录。请点“查看原病例”选择下一段。":
                available==0?"此记录缺少可恢复的起点。可查看事件轴或重开完整病例。":
                point==null?"可重练 "+available+" 段。灰色阶段尚未到达或缺少有效起点。\n重练单独记录，保留原错误。完成本段后自动返回大厅。":
                r.mode+"    "+Titles[chosenBatch]+"    "+point.Range+"\n新建独立记录，完成后返回大厅。原病例保留，不计整台通关。";
        }
        void BeginPractice()
        {
            var r=SelectedRecord;
            if(IsLoading || HallRigUI.GameplayPaused || AnyHeld() || ProcedureCheckpoint.Find(r,chosenBatch)==null)
            { restoreHint.text="请先放下器械并选择可用的阶段。"; return; }
            var current=TrainingSession.Current;
            if(current && (current.Source!=r || current.Record.practiceBatch!=chosenBatch))
            { restoreHint.text="当前已有待载入的训练，请先重试原选择。"; return; }
            if(!HallRecords.SaveAll()) { restoreHint.text="保存失败，请重试。"+HallRecords.LastError; return; }
            var session=TrainingSession.Begin(r.mode,r,chosenBatch);
            if(!session) { restoreHint.text="阶段起点不可用，请重新选择。"; return; }
            restoreHint.text="正在恢复 "+session.StartPoint.Range+" …";
            session.LoadProcedure();
        }
    }
}
