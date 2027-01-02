using System;
using System.Linq;
using ShuQi.VR;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ShuQi.Editor
{
    public static class ProcedureIntakeSetup
    {
        const string ScenePath=QuestEnvironmentSetup.ProcedurePath;
        static readonly Color Navy=new Color32(12,32,47,255), White=new Color32(240,250,250,255),
            Aqua=new Color32(118,238,219,255), Tile=new Color32(27,58,76,255), Teal=new Color32(6,128,128,255);
        static Font font;

        public static void Install()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode before configuring intake");
            Scene scene=SceneManager.GetSceneByPath(ScenePath);
            bool opened=!scene.isLoaded;
            if(opened) scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
            if(scene.isDirty) throw new InvalidOperationException("Save your procedure edits before installing intake");
            var prev=SceneManager.GetActiveScene();
            try
            {
                SceneManager.SetActiveScene(scene);
                Transform Find(string key)=>scene.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<Transform>(true)).Single(t=>t.name==key);
                var root=Find("ProcedureRoomRoot");
                if(root.GetComponentInChildren<ProcedureIntake>(true)) throw new InvalidOperationException("Already installed");
                font=AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/art/VRProjects/Fonts/NotoSansSC-Regular.otf");
                if(!font) throw new InvalidOperationException("Missing Noto Sans SC");
                var go=new GameObject("ProcedureIntake");
                go.transform.SetParent(root,false);
                var intake=go.AddComponent<ProcedureIntake>();
                intake.gloveMesh=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/art/ProcedureRoom/T04/T04_Glove.fbx");
                intake.gloveMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/art/ProcedureRoom/T04/T04_Glove.mat");
                intake.forcepsTrainingMesh=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/art/LearningHall/ForcepsJaws.asset");
                intake.excisionStages=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/ExcisionStages.prefab");
                intake.contactRing=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/art/LearningHall/PlacementRing.obj");
                intake.scissorsTrainingMesh=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/art/LearningHall/ScissorsJaws.asset");
                intake.preop=go.AddComponent<PreopCheck>();
                intake.rig=Find("QuestRig").GetComponentInChildren<HallRigUI>();
                // Do not let AutoHand step up onto the low blockers under furniture.
                intake.rig.player.groundLayerMask=LayerMask.GetMask("TeleportFloor");
                PrefabUtility.RecordPrefabInstancePropertyModifications(intake.rig.player);
                intake.chartStand=Find("Spawn_Chart");
                intake.hygieneStand=Find("Spawn_HandHygiene");
                intake.exitStand=Find("Spawn_Exit");
                intake.bedsideStand=Find("Spawn_Operator");
                Find("QuestRig").SetPositionAndRotation(intake.chartStand.position,intake.chartStand.rotation);
                intake.nurseHead=Find("Nurse_PrimitivePlaceholder").Find("Head");
                intake.nurseHead.parent.Find("Cap").SetParent(intake.nurseHead,true);
                Find("NurseLabel").gameObject.SetActive(false);
                var old=Find("ChartCase_StaticUI");
                old.gameObject.SetActive(false);
                var target=new GameObject("BedsidePanelAnchor").transform;
                target.SetParent(go.transform,false);
                target.SetPositionAndRotation(intake.bedsideStand.position+new Vector3(1.14f,1.63f,-.31f),
                    intake.bedsideStand.rotation*Quaternion.Euler(0,15,0));
                intake.bedsidePanel=target;
                ConfigurePanel(intake,old.position+new Vector3(0,.31f,-.07f));
                var patient=Find("Patient_Prone_SourceModel").GetComponentInChildren<MeshCollider>();
                Physics.SyncTransforms();
                intake.band=Wristband(patient,go.transform);
                var tag=Rect(intake.band,"WristTag",0,0,360,116);
                tag.position=intake.band.position+new Vector3(0,.095f,-.04f);
                tag.rotation=Quaternion.LookRotation(tag.position-(intake.bedsideStand.position+Vector3.up*1.55f));
                tag.localScale=Vector3.one*.00045f;
                tag.gameObject.AddComponent<Canvas>().renderMode=RenderMode.WorldSpace;
                var ray=tag.gameObject.AddComponent<GraphicRaycaster>();
                ray.blockingObjects=GraphicRaycaster.BlockingObjects.ThreeD;
                ray.blockingMask=cameraMask;
                var pad=Plate(tag,"ReadWrist",0,0,360,116,Teal); pad.raycastTarget=true;
                intake.wristButton=pad.gameObject.AddComponent<Button>();
                intake.wristButton.targetGraphic=pad;
                Label(pad.transform,"Label","读取腕带",0,0,336,112,48,White,TextAnchor.MiddleCenter);
                tag.gameObject.SetActive(false);
                foreach(var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if(t.name=="SM_OPR_Table_02" || t.name=="SM_OPR_Table_03" || t.name=="SM_OPR_Bed_02" || t.name=="SM_OPR_Cabinet_01_Full")
                        ProtectFurniture(t);
                }
                EditorSceneManager.MarkSceneDirty(scene);
                if(!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save intake");
                Debug.Log("INTAKE INSTALLED / "+intake.chartStand.position+" / wrist "+intake.band.position);
            }
            finally
            {
                if(prev.isLoaded) SceneManager.SetActiveScene(prev);
                if(opened) EditorSceneManager.CloseScene(scene,true);
            }
        }

        static Material EnsureRoomMaterial(string name,Color color,bool unlit=false)
        {
            const string dir="Assets/_Project/art/ProcedureRoom/Materials";
            string path=dir+"/"+name+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m)
            {
                m=new Material(Shader.Find(unlit?"Universal Render Pipeline/Unlit":"Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m,path);
            }
            if(m.HasProperty("_BaseColor")) m.SetColor("_BaseColor",color);
            m.color=color;
            EditorUtility.SetDirty(m);
            return m;
        }

        [MenuItem("ShuQi/Procedure Room/Configure Preop Check (S07-S12)")]
        public static void InstallPreop()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode before configuring S07");
            Scene scene=SceneManager.GetSceneByPath(ScenePath);
            bool opened=!scene.isLoaded;
            if(opened) scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
            if(scene.isDirty) throw new InvalidOperationException("Save your procedure scene edits before configuring S07");
            try
            {
                var root=scene.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<Transform>(true)).Single(t=>t.name=="ProcedureRoomRoot");
                var intake=root.GetComponentInChildren<ProcedureIntake>(true);
                if(!intake) throw new InvalidOperationException("ProcedureIntake missing; run Install first");
                var checks=intake.GetComponents<PreopCheck>();
                if(checks.Length>1) throw new InvalidOperationException("Duplicate PreopCheck on ProcedureIntake");
                var preop=checks.Length==1?checks[0]:intake.gameObject.AddComponent<PreopCheck>();
                bool changed=false;
                if(preop.cards==null || preop.cards.Length<3 || preop.cards.Any(c=>string.IsNullOrWhiteSpace(c.shortLabel)))
                {
                    preop.cards=PreopCheck.DefaultCards();
                    changed=true;
                }
                int neededActions=Mathf.Max(4,preop.cards.Length+1);
                if(intake.actions!=null && intake.actions.Length>0 && intake.actions.Length<neededActions)
                {
                    int old=intake.actions.Length;
                    var template=intake.actions[old-1];
                    Array.Resize(ref intake.actions,neededActions);
                    for(int i=old;i<neededActions;i++)
                    {
                        var clone=UnityEngine.Object.Instantiate(template.gameObject,template.transform.parent);
                        clone.name="Action"+i;
                        clone.SetActive(false);
                        intake.actions[i]=clone.GetComponent<Button>();
                    }
                    changed=true;
                }
                var board=root.Find("BedsideChecklist_StaticUI");
                if(board && preop.bedsideBoard!=board)
                {
                    preop.bedsideBoard=board;
                    changed=true;
                }
                if(string.IsNullOrWhiteSpace(preop.consentPatientName)) { preop.consentPatientName=intake.patientName; changed=true; }
                if(string.IsNullOrWhiteSpace(preop.consentProcedure)) { preop.consentProcedure=intake.plannedProcedure; changed=true; }
                if(string.IsNullOrWhiteSpace(preop.consentSite)) { preop.consentSite=intake.plannedSite; changed=true; }
                if(intake.preop!=preop)
                {
                    intake.preop=preop;
                    changed=true;
                }
                preop.intake=intake;
                var violet=EnsureRoomMaterial("MarkerViolet",new Color(.42f,.24f,.88f),true);
                var guide=EnsureRoomMaterial("MarkerGuide",new Color(.28f,.92f,.82f),true);
                var metal=EnsureRoomMaterial("Metal",new Color(.48f,.56f,.58f));
                var white=EnsureRoomMaterial("White",new Color(.94f,.97f,.96f));
                var pale=EnsureRoomMaterial("Pale",new Color(.71f,.87f,.85f));
                var cloth=EnsureRoomMaterial("SurgicalDrape",new Color(.20f,.47f,.48f));
                var spotMat=EnsureRoomMaterial("LightSpot",new Color(1f,.98f,.84f),true);
                var amber=EnsureRoomMaterial("SharpsAmber",new Color(.94f,.65f,.18f),true);
                bool hadSite=preop.patientReferenceRoot && preop.operationSiteRoot && preop.markerPen && preop.inkTrail;
                bool hadPos=preop.headSupportSocket && preop.limbSupportSocket && preop.privacyCoverSocket && preop.limbSupport && preop.foldedPrivacyCover;
                bool hadWork=preop.lightHeadPivot && preop.surgicalSpotLight && preop.instrumentReachTarget && preop.handoffReachTarget;
                bool hadSignIn=preop.preparationArea && preop.preparationStand && preop.preparedSupplyPack && preop.preparationReadyBeacon;
                preop.EnsureSiteRig(violet,guide,metal,white);
                preop.EnsurePositioningRig(pale,cloth,guide,metal,white);
                preop.EnsureWorkspaceRig(guide,spotMat,metal,amber);
                preop.EnsureSignInRig(guide,pale,white);
                if(!hadSite || !hadPos || !hadWork || !hadSignIn) changed=true;
                AssetDatabase.SaveAssets();
                if(changed || scene.isDirty)
                {
                    EditorUtility.SetDirty(intake);
                    EditorUtility.SetDirty(preop);
                    EditorSceneManager.MarkSceneDirty(scene);
                    if(!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save PreopCheck");
                }
                Debug.Log("PREOP S07-S12 READY / cards="+(preop.cards!=null?preop.cards.Length:0)+" / pen="+(preop.markerPen!=null)+" / sockets="+(preop.headSupportSocket!=null)+" / light="+(preop.surgicalSpotLight!=null)+" / prep="+(preop.preparedSupplyPack!=null));
            }
            finally
            {
                if(opened) EditorSceneManager.CloseScene(scene,true);
            }
        }

        static void ProtectFurniture(Transform furniture)
        {
            var parts=furniture.GetComponentsInChildren<Renderer>().Where(x=>x.enabled).ToArray();
            var bounds=parts[0].bounds;
            foreach(var p in parts) bounds.Encapsulate(p.bounds);
            void Box(string name,float height,float y,float margin)
            {
                var t=new GameObject(name).transform;
                t.position=new Vector3(bounds.center.x,y,bounds.center.z);
                t.SetParent(furniture,true);
                t.gameObject.AddComponent<BoxCollider>().size=new Vector3(bounds.size.x+margin,height,bounds.size.z+margin);
            }
            if(furniture.name=="SM_OPR_Table_02") Box("IntakeTableSurface",.035f,bounds.max.y-.0175f,0);
            // The teleporter accepts only TeleportFloor. A solid base blocks hits under open legs.
            Box("IntakeFootprint",.12f,.06f,.03f);
        }

        static Transform Wristband(MeshCollider body,Transform parent)
        {
            // Locate the nearer wrist on the existing prone mesh, below the fingertips.
            Vector3 Center(float z)
            {
                var total=Vector3.zero; int samples=0;
                for(float x=body.bounds.min.x;x<body.bounds.center.x-.07f;x+=.002f)
                {
                    var ray=new Ray(new Vector3(x,body.bounds.max.y+.1f,z),Vector3.down);
                    if(!body.Raycast(ray,out var hit,1.5f)) continue;
                    if(samples>0 && x-total.x/samples>.085f) break;
                    total+=hit.point; samples++;
                }
                if(samples==0) throw new Exception("Wrist not found at "+z);
                return total/samples;
            }
            float wz=body.bounds.max.z-.175f;
            var pivot=Center(wz)-Vector3.up*.024f;
            var axis=(Center(wz+.019f)-Center(wz-.019f)).normalized;
            var band=new GameObject("PatientWristband").transform;
            band.SetParent(parent,false);
            band.SetPositionAndRotation(pivot,Quaternion.FromToRotation(Vector3.up,axis));
            void Stripe(string name,float width,float radius,string mat)
            {
                var o=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                UnityEngine.Object.DestroyImmediate(o.GetComponent<Collider>());
                o.name=name; o.transform.SetParent(band,false);
                o.transform.localScale=new Vector3(radius,width*.5f,radius);
                o.GetComponent<Renderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/art/ProcedureRoom/Materials/"+mat+".mat");
            }
            Stripe("Band",.048f,.076f,"Teal"); Stripe("Label",.027f,.077f,"White");
            return band;
        }

        static RectTransform Rect(Transform parent,string name,float x,float y,float w,float h)
        {
            var o=new GameObject(name,typeof(RectTransform)); o.layer=5;
            var r=(RectTransform)o.transform;
            r.SetParent(parent,false); r.sizeDelta=new Vector2(w,h); r.anchoredPosition=new Vector2(x,y);
            return r;
        }

        static Image Plate(Transform parent,string name,float x,float y,float w,float h,Color tint)
        {
            var image=Rect(parent,name,x,y,w,h).gameObject.AddComponent<Image>();
            image.color=tint; image.raycastTarget=false;
            return image;
        }

        static Text Label(Transform parent,string name,string value,float x,float y,float w,float h,int size,Color color,TextAnchor align=TextAnchor.MiddleLeft)
        {
            var label=Rect(parent,name,x,y,w,h).gameObject.AddComponent<Text>();
            label.text=value;label.font=font; label.fontSize=size; label.color=color;label.alignment=align;
            label.raycastTarget=false; label.lineSpacing=1.1f; label.verticalOverflow=VerticalWrapMode.Overflow;
            return label;
        }

        static int cameraMask => ~LayerMask.GetMask("Hand","HandPlayer","Grabbing","Ignore Raycast");
        static void ConfigurePanel(ProcedureIntake c,Vector3 center)
        {
            var root=Rect(c.transform,"IntakePanel",0,0,1280,760);
            root.position=center; root.localScale=Vector3.one*.00092f;
            c.panel=root.gameObject.AddComponent<Canvas>();
            c.panel.renderMode=RenderMode.WorldSpace;
            c.panel.sortingOrder=20;
            var ray=root.gameObject.AddComponent<GraphicRaycaster>();
            ray.blockingObjects=GraphicRaycaster.BlockingObjects.ThreeD;
            ray.blockingMask=cameraMask;
            Plate(root,"Background",0,0,1280,760,Navy).raycastTarget=true;
            Plate(root,"Header",0,320,1280,120,Tile);
            Plate(root,"Accent",-600,320,8,51,Aqua);
            c.stageLabel=Label(root,"Step","S05    术前病历",-319,320,510,83,44,White);
            c.caseLabel=Label(root,"Case",TrainingRecord.CaseLabel+"    /    引导学习",259,320,620,79,33,Aqua,TextAnchor.MiddleRight);
            c.progress=Label(root,"Count","01  /  04",-502,227,153,54,26,Aqua);
            c.segments=new Image[8];
            for(int i=0;i<8;i++) c.segments[i]=Plate(root,"Segment"+i,-405+i*42,226,36,8,i<2?Aqua:Tile);
            var map=Plate(root,"BackMap",-420,65,302,250,Tile);
            c.diagram=map.gameObject;
            Rect(map.transform,"Body",0,18,182,194).gameObject.AddComponent<BackDiagram>().raycastTarget=false;
            Label(map.transform,"Site","上背部  ·  示意",0,-88,280,52,28,White,TextAnchor.MiddleCenter);
            c.heading=Label(root,"Title","病例摘要",167,155,811,72,48,White);
            c.description=Label(root,"Details","模拟患者    林安        出生日期    1988-06-12\n部位    上背部       单发  /  浅表\n术前评估    已完成，符合本例训练范围",167,22,811,169,34,White);
            Plate(root,"Divider",0,-96,1144,2,Tile);
            c.note=Label(root,"Hint","先核对患者资料与病灶位置，再查看预定方案。",0,-150,1144,94,32,Aqua);
            c.actions=new Button[4];
            for(int i=0;i<4;i++)
            {
                var bg=Plate(root,"Action"+i,0,-271,1144,108,i==0?Teal:Tile);
                bg.raycastTarget=true;
                var b=c.actions[i]=bg.gameObject.AddComponent<Button>(); b.targetGraphic=bg;
                var nav=b.navigation; nav.mode=Navigation.Mode.None;b.navigation=nav;
                var colors=b.colors; colors.highlightedColor=new Color(.65f,1,.9f); colors.pressedColor=new Color(.5f,.8f,.8f);colors.fadeDuration=.05f; b.colors=colors;
                var r=Label(bg.transform,"Label","查看手术计划",0,0,0,0,37,White,TextAnchor.MiddleCenter).rectTransform;
                r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.sizeDelta=new Vector2(-12,-8);
                b.gameObject.SetActive(i==0);
            }
            Label(root,"Footer","术启     /     模拟训练                                      右手 B 键  ·  暂停与返回",0,-350,1144,44,24,new Color(.67f,.83f,.84f),TextAnchor.MiddleCenter);
        }
    }
}
