using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Autohand;
using ShuQi.VR;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace ShuQi.Editor
{
    [InitializeOnLoad]
    public static class LearningHallSetup
    {
        static readonly string Work=Path.GetFullPath("Temp/LearningHallChecks");
        const string Request="Temp/LearningHallSetup.request";
        const string ScenePath=QuestEnvironmentSetup.ScenePath;
        const string RigPath="Assets/_Project/Prefabs/QuestRig.prefab";
        static Font font;
        static readonly Color Ink=new Color(.035f,.095f,.13f), Teal=new Color(.035f,.46f,.48f), Light=new Color(.78f,.9f,.9f);
        static double ready=EditorApplication.timeSinceStartup+2;
        static LearningHallSetup() { Directory.CreateDirectory(Work); EditorApplication.update+=Dispatch; }
        static void Dispatch()
        {
            if(EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.timeSinceStartup<ready || !File.Exists(Request)) return;
            string command=File.ReadAllText(Request).Trim(); File.Delete(Request);
            try
            {
                if(command=="apply") Apply();
                else if(command=="validate") Validate();
                else if(command=="playtest") { File.WriteAllText("Temp/HallRuntimeCheck.active","1"); EditorApplication.isPlaying=true; }
                else if(command=="procedure") { File.WriteAllText("Temp/HallRuntimeCheck.active","procedure"); EditorApplication.isPlaying=true; }
                else if(command=="preop") ProcedureIntakeSetup.InstallPreop();
                else if(command=="views") ExportViews();
                else if(command=="polish") Polish();
                else if(command=="materials") FinishMaterials();
                else if(command=="fingertip") ConfigureFingertipPointer();
                else if(command=="rings") ConfigurePlacementRings();
                else if(command=="scalpel") ConfigureScalpelAssembly();
                else if(command=="instruments") ConfigureInstruments();
                else if(command=="drills") ConfigureDrills();
                else throw new ArgumentException("Unknown hall request");
                File.WriteAllText(Work+"/command-result.txt","PASS "+command);
            }
            catch(Exception e) { File.WriteAllText(Work+"/command-result.txt","FAIL "+command+"\n"+e); Debug.LogException(e); }
        }
        static void Require(bool value,string message) { if(!value) throw new Exception(message); }
        static Transform Find(Scene scene,string name) => scene.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t=>t.name==name);
        static GameObject Group(Transform parent,string name)
        { var o=new GameObject(name); o.transform.SetParent(parent,false); return o; }
        static RectTransform Rect(Transform parent,string name,Vector2 pos,Vector2 size)
        {
            var o=new GameObject(name,typeof(RectTransform)); o.transform.SetParent(parent,false);
            var rect=o.GetComponent<RectTransform>(); rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f); rect.anchoredPosition=pos; rect.sizeDelta=size; o.layer=5; return rect;
        }
        static Text Label(Transform parent,string name,string value,Vector2 pos,Vector2 size,int fontSize=40,TextAnchor alignment=TextAnchor.MiddleCenter)
        {
            var r=Rect(parent,name,pos,size); var t=r.gameObject.AddComponent<Text>(); t.font=font; t.fontSize=fontSize; t.color=Color.white; t.alignment=alignment; t.text=value;
            t.horizontalOverflow=HorizontalWrapMode.Wrap; t.verticalOverflow=VerticalWrapMode.Overflow; t.raycastTarget=false; return t;
        }
        static Button Button(Transform parent,string name,string value,Vector2 pos,Vector2 size)
        {
            var rect=Rect(parent,name,pos,size); var image=rect.gameObject.AddComponent<Image>(); image.color=new Color(.11f,.23f,.28f); image.raycastTarget=true;
            var button=rect.gameObject.AddComponent<Button>(); button.targetGraphic=image;
            var c=button.colors; c.highlightedColor=new Color(.75f,1,1); c.pressedColor=new Color(.6f,.8f,.8f); c.selectedColor=Color.white; c.disabledColor=new Color(.4f,.45f,.45f); button.colors=c;
            var nav=button.navigation; nav.mode=Navigation.Mode.None; button.navigation=nav;
            Label(rect,"Label",value,Vector2.zero,size-new Vector2(30,12),size.y<90?30:43); return button;
        }
        static GameObject Page(Transform parent,string name)
        { var rect=Rect(parent,name,Vector2.zero,new Vector2(2180,1070)); return rect.gameObject; }
        static Canvas Canvas(Transform parent,string name,Vector2 size,float scale=.001f)
        {
            var rect=Rect(parent,name,Vector2.zero,size); rect.localScale=Vector3.one*scale;
            var canvas=rect.gameObject.AddComponent<Canvas>(); canvas.renderMode=RenderMode.WorldSpace; canvas.sortingOrder=20;
            var ray=rect.gameObject.AddComponent<GraphicRaycaster>(); ray.blockingObjects=GraphicRaycaster.BlockingObjects.ThreeD; ray.blockingMask=UIBlockingMask();
            return canvas;
        }

        [MenuItem("ShuQi/Learning Hall/Apply Configuration")]
        public static void Apply()
        {
            Require(!EditorApplication.isPlaying,"Exit Play Mode first");
            var scene=SceneManager.GetSceneByPath(ScenePath);
            if(!scene.isLoaded) scene=EditorSceneManager.OpenScene(ScenePath);
            if(scene.isDirty) Require(EditorSceneManager.SaveScene(scene),"Cannot save current edits");
            font=AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/art/VRProjects/Fonts/NotoSansSC-Regular.otf"); Require(font,"Chinese font missing");
            ConfigureRig();
            var root=Find(scene,"LearningHallRoot"); Require(root,"LearningHallRoot missing");
            var feature=Find(scene,"LearningHallFeatures"); if(feature) Object.DestroyImmediate(feature.gameObject);
            feature=Group(root,"LearningHallFeatures").transform;
            var hall=feature.gameObject.AddComponent<LearningHallController>();
            hall.bench=Find(scene,"C_TrainingBench_ImportedModels"); hall.spawn=Find(scene,"Spawn_Learning");
            hall.trainingStand=Group(feature,"Stand_Training").transform; hall.trainingStand.position=new Vector3(.17f,0,.145f);
            ConfigureUI(scene,hall);
            ConfigureTools(scene,hall);
            SetupDrills(hall);
            ConfigureCaseBoard(scene);
            var diagnostics=Find(scene,"LegacyDiagnostics_Preserved"); if(diagnostics) diagnostics.gameObject.SetActive(false);
            FixMaterials();
            EditorSceneManager.MarkSceneDirty(scene); Require(EditorSceneManager.SaveScene(scene),"Cannot save learning hall");
            AssetDatabase.SaveAssets();
            Validate(); ExportViews();
        }

        static void ConfigureRig()
        {
            var rig=PrefabUtility.LoadPrefabContents(RigPath);
            try
            {
                var previous=rig.transform.Find("HallUI"); if(previous) Object.DestroyImmediate(previous.gameObject);
                var root=Group(rig.transform,"HallUI").transform;
                var driver=root.gameObject.AddComponent<HallRigUI>();
                driver.player=rig.GetComponentInChildren<AutoHandPlayer>(true); driver.teleporter=rig.GetComponentInChildren<Teleporter>(true);
                driver.leftController=rig.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Left Controller");
                driver.rightController=rig.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Right Controller");
                var system=Group(root,"Hall EventSystem"); system.AddComponent<EventSystem>(); system.AddComponent<AutoInputModule>();
                var pointer=Group(root,"UI Pointer"); pointer.layer=5;
                var line=pointer.AddComponent<LineRenderer>(); line.useWorldSpace=true; line.positionCount=10; line.startWidth=.0025f; line.endWidth=.004f;
                line.sharedMaterial=Material("HallUIRay",new Color(.15f,.95f,.86f),true); line.startColor=line.endColor=new Color(.15f,.95f,.86f); line.shadowCastingMode=ShadowCastingMode.Off; line.receiveShadows=false;
                var marker=GameObject.CreatePrimitive(PrimitiveType.Sphere); marker.name="UI Cursor"; marker.transform.SetParent(pointer.transform,false); marker.transform.localScale=Vector3.one*.012f;
                Object.DestroyImmediate(marker.GetComponent<Collider>()); marker.GetComponent<Renderer>().sharedMaterial=line.sharedMaterial;
                driver.pointer=pointer.AddComponent<FingertipUIPointer>(); driver.pointer.raycastLength=4; driver.pointer.UILayer=1<<5; driver.pointer.hitPointMarker=marker; driver.pointer.useSmoothing=false;
                driver.pointer.finger=driver.player.handRight.fingers.Single(f=>f.fingerType==FingerEnum.index);
                var canvas=Canvas(root,"PauseCanvas",new Vector2(1000,700)); driver.pauseCanvas=canvas;
                var bg=Rect(canvas.transform,"Background",Vector2.zero,new Vector2(1000,700)).gameObject.AddComponent<Image>(); bg.color=Ink; bg.raycastTarget=false;
                Label(canvas.transform,"Title","术启 / 暂停与返回",new Vector2(0,285),new Vector2(920,80),46);
                driver.pauseStatus=Label(canvas.transform,"Status","右手 B 键暂停 / 继续",new Vector2(0,125),new Vector2(920,210),34);
                driver.resumeButton=Button(canvas.transform,"Resume","继续",new Vector2(0,-65),new Vector2(860,85));
                driver.returnButton=Button(canvas.transform,"ReturnHall","返回大厅 / 主页",new Vector2(0,-170),new Vector2(860,85));
                driver.quitButton=Button(canvas.transform,"SaveQuit","保存并退出",new Vector2(0,-275),new Vector2(860,85));
                canvas.gameObject.SetActive(false);
                var camera=rig.GetComponentInChildren<Camera>(true);
                var fade=Canvas(camera.transform,"SceneFade",new Vector2(2200,2200)); Object.DestroyImmediate(fade.GetComponent<GraphicRaycaster>());
                fade.transform.localPosition=new Vector3(0,0,.12f); fade.sortingOrder=1000;
                var black=Rect(fade.transform,"Black",Vector2.zero,new Vector2(2200,2200)).gameObject.AddComponent<Image>(); black.color=Color.black; black.raycastTarget=false;
                driver.fade=fade.gameObject.AddComponent<CanvasGroup>(); driver.fade.alpha=0; driver.fade.blocksRaycasts=false; driver.fade.interactable=false;
                PrefabUtility.SaveAsPrefabAsset(rig,RigPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(rig); }
        }

        [MenuItem("ShuQi/Learning Hall/Use TEST GrabPointer UI Ray")]
        public static void ConfigureFingertipPointer()
        {
            var rig=PrefabUtility.LoadPrefabContents(RigPath);
            try
            {
                var driver=rig.GetComponentInChildren<HallRigUI>(true);
                var old=rig.GetComponentInChildren<HandCanvasPointer>(true);
                Require(driver && old,"Shared rig UI pointer missing");
                if(!(old is FingertipUIPointer))
                {
                    driver.pointer=old.gameObject.AddComponent<FingertipUIPointer>();
                    driver.pointer.hitPointMarker=old.hitPointMarker;
                    driver.pointer.raycastLength=old.raycastLength; driver.pointer.UILayer=old.UILayer;
                    driver.pointer.autoShowTarget=old.autoShowTarget;
                    driver.pointer.forwardPointerSmoothing=old.forwardPointerSmoothing;
                    driver.pointer.StartSelect=old.StartSelect; driver.pointer.StopSelect=old.StopSelect;
                    driver.pointer.StartPoint=old.StartPoint; driver.pointer.StopPoint=old.StopPoint;
                    Object.DestroyImmediate(old);
                }
                else driver.pointer=(FingertipUIPointer)old;
                driver.pointer.finger=driver.player.handRight.fingers.Single(f=>f.fingerType==FingerEnum.index);
                driver.pointer.useSmoothing=false;
                PrefabUtility.SaveAsPrefabAsset(rig,RigPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(rig); }
        }

        static void ConfigureUI(Scene scene,LearningHallController hall)
        {
            var canvas=Find(scene,"EntryAndReviewCanvas").GetComponent<Canvas>();
            var legacy=canvas.transform.Find("LegacyStaticPanel");
            if(!legacy)
            {
                legacy=Group(canvas.transform,"LegacyStaticPanel").transform;
                foreach(Transform child in canvas.transform.Cast<Transform>().ToArray()) if(child!=legacy) child.SetParent(legacy,true);
                legacy.gameObject.SetActive(false);
            }
            var old=canvas.transform.Find("InteractiveHallUI"); if(old) Object.DestroyImmediate(old.gameObject);
            hall.uiRoot=Rect(canvas.transform,"InteractiveHallUI",Vector2.zero,new Vector2(2180,1070));
            if(!canvas.GetComponent<GraphicRaycaster>()) canvas.gameObject.AddComponent<GraphicRaycaster>().blockingObjects=GraphicRaycaster.BlockingObjects.ThreeD;
            canvas.GetComponent<GraphicRaycaster>().blockingMask=UIBlockingMask();
            var bg=Rect(hall.uiRoot,"Background",Vector2.zero,new Vector2(2180,1070)).gameObject.AddComponent<Image>(); bg.color=Ink; bg.raycastTarget=true;
            hall.homePage=Page(hall.uiRoot,"HomePage"); var home=hall.homePage.transform;
            Label(home,"Brand","术启  /  SURGICAL LEARNING HUB",new Vector2(-290,440),new Vector2(1400,80),43,TextAnchor.MiddleLeft);
            Button(home,"Save","保存",new Vector2(660,440),new Vector2(230,80)); Button(home,"Quit","退出",new Vector2(920,440),new Vector2(230,80));
            Label(home,"Title","从这里，开启第一台手术",new Vector2(0,315),new Vector2(2040,130),74);
            Button(home,"ModeGuided","引导学习\n跟随逐步提示",new Vector2(-515,145),new Vector2(970,155));
            Button(home,"ModeIndependent","自主练习\n保留求助与安全提示",new Vector2(515,145),new Vector2(970,155));
            Button(home,"OpenCase","认识病例",new Vector2(-765,-55),new Vector2(475,125));
            Button(home,"OpenCalibration","站位与台高",new Vector2(-255,-55),new Vector2(475,125));
            Button(home,"OpenPractice","器械练习",new Vector2(255,-55),new Vector2(475,125));
            Button(home,"OpenReview","操作复盘",new Vector2(765,-55),new Vector2(475,125));
            Button(home,"StartSurgery","开始手术  →  小手术操作室",new Vector2(0,-290),new Vector2(2000,170)).image.color=Teal;
            Label(home,"FreeEntry","自由选择，不设练习门槛 · CASE01 成人上背部浅表脂肪瘤",new Vector2(0,-420),new Vector2(2030,70),32);

            hall.detailPage=Page(hall.uiRoot,"DetailPage"); var detail=hall.detailPage.transform;
            hall.detailTitle=Label(detail,"DetailTitle","病例 / 操作复盘",new Vector2(0,440),new Vector2(2020,90),54);
            var viewport=Rect(detail,"Viewport",new Vector2(0,40),new Vector2(1970,650));
            var vi=viewport.gameObject.AddComponent<Image>(); vi.color=new Color(.055f,.13f,.17f); vi.raycastTarget=false;
            viewport.gameObject.AddComponent<RectMask2D>();
            var content=Rect(viewport,"Content",Vector2.zero,new Vector2(1870,650)); content.anchorMin=new Vector2(.5f,1); content.anchorMax=new Vector2(.5f,1); content.pivot=new Vector2(.5f,1); content.anchoredPosition=Vector2.zero;
            hall.detailText=content.gameObject.AddComponent<Text>(); hall.detailText.font=font; hall.detailText.fontSize=37; hall.detailText.color=Light; hall.detailText.alignment=TextAnchor.UpperLeft; hall.detailText.raycastTarget=false; hall.detailText.verticalOverflow=VerticalWrapMode.Overflow;
            hall.detailScroll=viewport.gameObject.AddComponent<ScrollRect>(); hall.detailScroll.viewport=viewport; hall.detailScroll.content=content; hall.detailScroll.horizontal=false; hall.detailScroll.movementType=ScrollRect.MovementType.Clamped;
            hall.reviewActions=Group(detail,"ReviewActions");
            Button(hall.reviewActions.transform,"PreviousReport","上一条",new Vector2(-760,-345),new Vector2(400,90)); Button(hall.reviewActions.transform,"NextReport","下一条",new Vector2(-330,-345),new Vector2(400,90));
            Button(hall.reviewActions.transform,"ReviewPractice","大厅重练",new Vector2(200,-345),new Vector2(520,90)); Button(hall.reviewActions.transform,"RetryFullCase","重开完整病例",new Vector2(760,-345),new Vector2(520,90));
            Button(detail,"ScrollUp","上翻",new Vector2(-800,-445),new Vector2(350,80)); Button(detail,"ScrollDown","下翻",new Vector2(800,-445),new Vector2(350,80)); Button(detail,"DetailBack","返回主页",new Vector2(0,-445),new Vector2(780,80));

            hall.calibrationPage=Page(hall.uiRoot,"CalibrationPage"); var settings=hall.calibrationPage.transform;
            hall.settingsStatus=Label(settings,"SettingsStatus","S02 站位与舒适度",new Vector2(-450,70),new Vector2(1070,760),41,TextAnchor.UpperLeft);
            Button(settings,"BenchUp","台面 +2.5 cm",new Vector2(600,310),new Vector2(680,110)); Button(settings,"BenchDown","台面 −2.5 cm",new Vector2(600,170),new Vector2(680,110));
            Button(settings,"LeftHanded","左手 UI 指针",new Vector2(600,10),new Vector2(680,110)); Button(settings,"RightHanded","右手 UI 指针",new Vector2(600,-130),new Vector2(680,110));
            Button(settings,"Recenter","重定位到入口",new Vector2(-510,-345),new Vector2(920,110)); Button(settings,"TrainingStand","到训练台前",new Vector2(510,-345),new Vector2(920,110));
            Button(settings,"CalibrationBack","返回主页",new Vector2(0,-465),new Vector2(1000,75));

            hall.practicePage=Page(hall.uiRoot,"PracticePage"); var practice=hall.practicePage.transform;
            hall.practiceStatus=Label(practice,"PracticeStatus","S03 基础练习",new Vector2(0,100),new Vector2(1920,740),44,TextAnchor.UpperLeft);
            Button(practice,"StartPractice","开始 / 重试",new Vector2(-700,-330),new Vector2(600,125)); Button(practice,"ResetTools","复位器械",new Vector2(0,-330),new Vector2(600,125)); Button(practice,"PracticeToSurgery","开始手术",new Vector2(700,-330),new Vector2(600,125));
            Button(practice,"PracticeBack","返回主页（可随时离开）",new Vector2(0,-465),new Vector2(1700,75));
            hall.notice=Label(hall.uiRoot,"Notice","自由选择，无进入门槛",new Vector2(0,-520),new Vector2(2120,40),24);
            hall.detailPage.SetActive(false); hall.calibrationPage.SetActive(false); hall.practicePage.SetActive(false);
            foreach(var image in canvas.GetComponentsInChildren<Graphic>(true)) image.gameObject.layer=5;
            var status=Find(scene,"Status"); if(status) status.GetComponent<Text>().text="自由选择：认识病例 / 调整站位 / 基础练习 / 开始手术";
        }

        static Bounds Bounds(GameObject obj)
        {
            var renderers=obj.GetComponentsInChildren<Renderer>(true); Require(renderers.Length>0,"Model without renderers: "+obj.name);
            var b=renderers[0].bounds; foreach(var r in renderers.Skip(1)) b.Encapsulate(r.bounds); return b;
        }
        [MenuItem("ShuQi/Learning Hall/Configure Scalpel Assembly")]
        public static void ConfigureScalpelAssembly()
        {
            Require(!EditorApplication.isPlaying,"Exit Play Mode first");
            var scene=SceneManager.GetSceneByPath(ScenePath);
            if(!scene.isLoaded) scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
            var hall=Find(scene,"LearningHallFeatures").GetComponent<LearningHallController>();
            SetupScalpelAssembly(scene,hall);
            EditorSceneManager.MarkSceneDirty(scene); Require(EditorSceneManager.SaveScene(scene),"Cannot save scalpel assembly");
            ExportViews();
        }
        static void SetupScalpelAssembly(Scene scene,LearningHallController hall)
        {
            var handle=Find(scene,"Training_Scalpel").GetComponent<HallTool>();
            var existing=handle.GetComponent<ScalpelAssembly>();
            if(existing)
            {
                if(!existing.bladeHome) { existing.bladeHome=Group(handle.home,"BladeHome").transform; existing.bladeHome.SetPositionAndRotation(existing.blade.transform.position,existing.blade.transform.rotation); }
                return;
            }
            var handleModel=handle.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="SM_OPR_Scalpel_Handle_01");
            var bladeModel=handle.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="SM_OPR_Scalpel_01");
            var bladeBounds=Bounds(bladeModel.gameObject);
            var bladeRoot=Group(handle.transform.parent,"Training_ScalpelBlade").transform;
            bladeRoot.SetPositionAndRotation(bladeBounds.center,handle.transform.rotation);
            bladeModel.SetParent(bladeRoot,true);
            foreach(var t in bladeRoot.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=LayerMask.NameToLayer("Grabbable");
            var bladeBox=bladeRoot.gameObject.AddComponent<BoxCollider>();
            bladeBox.size=new Vector3(Mathf.Max(.008f,bladeBounds.size.x),Mathf.Max(.006f,bladeBounds.size.y),bladeBounds.size.z);
            var body=bladeRoot.gameObject.AddComponent<Rigidbody>(); body.mass=.008f; body.drag=.15f; body.angularDrag=.8f;
            body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic; body.interpolation=RigidbodyInterpolation.Interpolate;
            var blade=bladeRoot.gameObject.AddComponent<Grabbable>(); blade.singleHandOnly=true; blade.allowHeldSwapping=true; blade.throwPower=.35f; blade.makeChildrenGrabbable=true;
            var handleBounds=Bounds(handleModel.gameObject); var handleBox=handle.GetComponent<BoxCollider>();
            handleBox.center=handle.transform.InverseTransformPoint(handleBounds.center);
            handleBox.size=new Vector3(Mathf.Max(.008f,handleBounds.size.x),Mathf.Max(.008f,handleBounds.size.y),handleBounds.size.z);
            var assembly=handle.gameObject.AddComponent<ScalpelAssembly>(); assembly.handle=handle; assembly.blade=blade;
            assembly.bladeHome=Group(handle.home,"BladeHome").transform; assembly.bladeHome.SetPositionAndRotation(bladeRoot.position,bladeRoot.rotation);
            var socket=Group(handle.transform,"BladeSocket").AddComponent<PlacePoint>(); assembly.socket=socket;
            // Model-local tongue and slot centres measured from these two imported meshes.
            Vector3 tongue=handleModel.TransformPoint(new Vector3(-.0475f,.003f,-.0019f));
            Vector3 slot=bladeModel.TransformPoint(new Vector3(-.1829f,.000428f,0));
            Quaternion alignment=handleModel.rotation*Quaternion.Inverse(bladeModel.rotation);
            socket.transform.SetPositionAndRotation(tongue-alignment*(slot-bladeRoot.position),alignment*bladeRoot.rotation);
            socket.placedOffset=socket.transform; socket.placeRadius=.028f;
            socket.grabbablePlacePoint=false; socket.heldPlaceOnly=true; socket.forcePlace=true; socket.forceHandRelease=true;
            socket.parentOnPlace=true; socket.disableRigidbodyOnPlace=true; socket.disableGrabOnPlace=true;
            socket.disablePlacePointOnPlace=false; socket.makePlacedKinematic=false;
            socket.onlyAllows=new List<Grabbable>{blade}; socket.dontAllows=new List<Grabbable>();
            socket.placeNames=socket.blacklistNames=Array.Empty<string>(); socket.placeLayers=LayerMask.GetMask("Grabbable");
        }
        static Material Material(string name,Color color,bool unlit=false)
        {
            Directory.CreateDirectory("Assets/_Project/Materials/HallFeatures");
            string p="Assets/_Project/Materials/HallFeatures/"+name+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(p);
            if(!m) { m=new Material(Shader.Find(unlit?"Universal Render Pipeline/Unlit":"Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m,p); }
            m.color=color; return m;
        }
        static void SetPlacementRing(Renderer visual)
        {
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/art/LearningHall/PlacementRing.obj");
            Require(mesh && Mathf.Abs(mesh.bounds.size.x-1)<.001f && Mathf.Abs(mesh.bounds.size.z-1)<.001f,"Placement ring mesh missing or incorrectly scaled");
            visual.GetComponent<MeshFilter>().sharedMesh=mesh;
            visual.transform.localScale=new Vector3(.24f,.002f,.24f);
        }
        [MenuItem("ShuQi/Learning Hall/Use Hollow Placement Rings")]
        public static void ConfigurePlacementRings()
        {
            Require(!EditorApplication.isPlaying,"Exit Play Mode first");
            var scene=SceneManager.GetSceneByPath(ScenePath);
            if(!scene.isLoaded) scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
            var hall=Find(scene,"LearningHallFeatures").GetComponent<LearningHallController>();
            Require(hall && hall.tools.Length==3,"Expected three demonstration tools");
            var reports=new List<string>();
            foreach(var tool in hall.tools)
            {
                Require(tool && tool.home && tool.slotRenderer && tool.slotRenderer.GetComponent<MeshFilter>(),"Placement visual missing");
                Require(!tool.slotRenderer.GetComponent<Collider>(),"Placement visual must not block the tool");
                SetPlacementRing(tool.slotRenderer);
                reports.Add("PASS "+tool.toolName+" hollow ring: outer 24 cm, inner 22.56 cm; existing renderer and placement references preserved");
            }
            EditorSceneManager.MarkSceneDirty(scene); Require(EditorSceneManager.SaveScene(scene),"Cannot save placement rings");
            File.WriteAllLines(Work+"/placement-rings.txt",reports); ExportViews();
        }
        static HallTool MakeTool(Scene scene,LearningHallController hall,string modelName,string rootName,string display,Transform homes)
        {
            var wrapper=Find(scene,rootName);
            if(!wrapper)
            {
                var model=Find(scene,modelName); Require(model,"Missing tool "+modelName);
                var b=Bounds(model.gameObject);
                wrapper=Group(model.parent,rootName).transform; wrapper.position=b.center;
                model.SetParent(wrapper,true);
                foreach(var collider in wrapper.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
                var box=wrapper.gameObject.AddComponent<BoxCollider>(); box.center=Vector3.zero; box.size=new Vector3(Mathf.Max(.008f,b.size.x),Mathf.Max(.008f,b.size.y),Mathf.Max(.008f,b.size.z));
                var body=wrapper.gameObject.AddComponent<Rigidbody>(); body.mass=.08f; body.drag=.15f; body.angularDrag=.8f; body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic; body.interpolation=RigidbodyInterpolation.Interpolate;
                var grab=wrapper.gameObject.AddComponent<Grabbable>(); grab.singleHandOnly=true; grab.allowHeldSwapping=true; grab.throwPower=.35f; grab.makeChildrenGrabbable=true;
                wrapper.gameObject.AddComponent<HallTool>();
            }
            foreach(var child in wrapper.GetComponentsInChildren<Transform>(true)) child.gameObject.layer=LayerMask.NameToLayer("Grabbable");
            var tool=wrapper.GetComponent<HallTool>(); tool.hall=hall; tool.toolName=display;
            tool.home=Group(homes,"Place_"+rootName.Replace("Training_","")).transform; tool.home.SetPositionAndRotation(wrapper.position,wrapper.rotation);
            var visual=GameObject.CreatePrimitive(PrimitiveType.Cube); visual.name="归位轮廓_"+display; visual.transform.SetParent(tool.home,false); visual.transform.localPosition=new Vector3(0,-.018f,0); Object.DestroyImmediate(visual.GetComponent<Collider>());
            tool.slotRenderer=visual.GetComponent<Renderer>(); tool.slotRenderer.sharedMaterial=Material("PlacementTarget",new Color(.2f,.48f,.5f)); tool.slotRenderer.shadowCastingMode=ShadowCastingMode.Off;
            SetPlacementRing(tool.slotRenderer);
            return tool;
        }
        [MenuItem("ShuQi/Learning Hall/Configure Trigger Instruments")]
        public static void ConfigureInstruments()
        {
            Require(!EditorApplication.isPlaying,"Exit Play Mode first");
            var scene=SceneManager.GetSceneByPath(ScenePath);
            if(!scene.isLoaded) scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
            var hall=Find(scene,"LearningHallFeatures").GetComponent<LearningHallController>();
            SetupJaws(hall.tools[1],true);
            SetupJaws(hall.tools[2],false);
            hall.uiRoot.Find("Background").GetComponent<Image>().raycastTarget=true;
            EditorSceneManager.MarkSceneDirty(scene);
            Require(EditorSceneManager.SaveScene(scene),"Cannot save instrument configuration");
        }
        static void SetupJaws(HallTool tool,bool forceps)
        {
            if(tool.jaws) return;
            var model=tool.GetComponentInChildren<LODGroup>(true);
            var source=model.GetLODs()[0].renderers[0];
            var path="Assets/_Project/art/LearningHall/"+(forceps?"Forceps":"Scissors")+"Jaws.asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            Require(mesh && mesh.blendShapeCount==1 && mesh.GetBlendShapeName(0)=="Open","Missing instrument mesh: "+path);
            // Recenter the grab body without disturbing the authored model or the placement ring.
            var world=model.transform.position;
            tool.transform.position=tool.home.position;
            model.transform.position=world;
            tool.GetComponent<BoxCollider>().center=tool.transform.InverseTransformPoint(source.bounds.center);
            var jaws=Group(model.transform,"TriggerJaws").AddComponent<SkinnedMeshRenderer>();
            jaws.gameObject.layer=tool.gameObject.layer;
            jaws.sharedMesh=mesh; jaws.sharedMaterials=source.sharedMaterials;
            jaws.localBounds=mesh.bounds;
            jaws.SetBlendShapeWeight(0,forceps?100f:0f);
            foreach(var r in model.GetComponentsInChildren<MeshRenderer>(true)) r.enabled=false;
            model.SetLODs(new[]{new LOD(0,new Renderer[]{jaws})});
            model.RecalculateBounds();
            tool.jaws=jaws;
        }
        static void ConfigureTools(Scene scene,LearningHallController hall)
        {
            var previous=hall.bench.Find("HallPlacementTargets"); if(previous) Object.DestroyImmediate(previous.gameObject);
            var homes=Group(hall.bench,"HallPlacementTargets").transform;
            hall.tools=new[]{MakeTool(scene,hall,"Scalpel_Assembly_Layout","Training_Scalpel","手术刀（示教）",homes),MakeTool(scene,hall,"SM_OPR_Thumb_Tissue_Forceps_01","Training_Forceps","镊子（示教）",homes),MakeTool(scene,hall,"SM_OPR_Surgical_Scissors_01","Training_Scissors","剪刀（示教）",homes)};
            hall.PracticeTool=hall.tools[1];
            SetupScalpelAssembly(scene,hall);
            var mat=Find(scene,"TrainingMat");
            if(mat && !mat.GetComponent<BoxCollider>()) mat.gameObject.AddComponent<BoxCollider>();
            foreach(var table in hall.bench.Cast<Transform>().Where(t=>t.name.StartsWith("SM_OPR_Table_02")))
            {
                if(table.Find("HallSurfaceCollider")) continue;
                var b=Bounds(table.gameObject); var surface=Group(table,"HallSurfaceCollider"); surface.transform.position=new Vector3(b.center.x,b.max.y-.02f,b.center.z);
                var box=surface.AddComponent<BoxCollider>(); box.size=new Vector3(b.size.x,.04f,b.size.z);
            }
            var floor=Find(scene,"LearningHallRoot").Find("01_RoomShell_PrimitivePlaceholder/Floor"); floor.gameObject.layer=LayerMask.NameToLayer("TeleportFloor");
            var target=Group(homes,"RotationTarget").transform; target.position=new Vector3(.18f,1.3f,.32f); target.rotation=Quaternion.Euler(0,0,90);
            hall.rotationTarget=target;
            SetupJaws(hall.tools[1],true);
            SetupJaws(hall.tools[2],false);
            var ghost=Object.Instantiate(hall.PracticeTool.transform.GetChild(0).gameObject,target,false); ghost.name="方向示意_待教学美术替换";
            foreach(var renderer in ghost.GetComponentsInChildren<Renderer>(true)) renderer.sharedMaterials=renderer.sharedMaterials.Select(_=>Material("RotationTarget",new Color(.96f,.7f,.2f),true)).ToArray();
            target.gameObject.SetActive(false);
        }
        static void ConfigureDrills()
        {
            var scene=SceneManager.GetSceneByPath(ScenePath);
            Require(scene.isLoaded && !scene.isDirty,"Open the saved learning hall first");
            var hall=Find(scene,"LearningHallFeatures").GetComponent<LearningHallController>();
            font=hall.practiceStatus.font;
            if(hall.drills) PositionDrills(hall.drills);
            else SetupDrills(hall);
            EditorSceneManager.MarkSceneDirty(scene);
            Require(EditorSceneManager.SaveScene(scene),"Could not save instrument drills");
            AssetDatabase.SaveAssets();
        }

        static void SetupDrills(LearningHallController hall)
        {
            var d=hall.drills=hall.gameObject.AddComponent<InstrumentDrills>();
            d.hall=hall;
            var page=hall.practicePage.transform;
            d.tabs=new Button[4];
            string[] names={"Basic","Assembly","Transfer","Cutting"};
            string[] labels={"基础练习","手术刀组装","镊子夹取","剪刀剪切"};
            for(int i=0;i<names.Length;i++)
            {
                var b=d.tabs[i]=Button(page,"Drill"+names[i],labels[i],new Vector2(-765+510*i,395),new Vector2(480,170));
                b.GetComponentInChildren<Text>(true).fontSize=36;
            }
            d.startLabel=page.Find("StartPractice/Label").GetComponent<Text>();
            hall.practiceStatus.rectTransform.anchoredPosition=new Vector2(0,12);
            hall.practiceStatus.rectTransform.sizeDelta=new Vector2(1910,490);
            hall.practiceStatus.fontSize=43;
            hall.practiceStatus.text="请选择练习项目";
            // Keep the rotation example below the main panel from the entrance.
            hall.rotationTarget.localPosition=new Vector3(.18f,1.145f,.48f);
            var root=Group(hall.bench,"InstrumentDrills").transform;
            var metal=Material("PracticeSteel",new Color(.44f,.62f,.67f));
            var ink=Material("PracticeInset",new Color(.045f,.15f,.21f));
            var white=Material("PracticeWhite",new Color(.94f,.97f,.96f));
            d.targetMaterial=Material("PracticeGold",new Color(1f,.60f,.08f),true);
            d.readyMaterial=Material("PracticeMint",new Color(.12f,1f,.52f),true);
            Transform Anchor(Transform parent,string name,Vector3 local)
            {
                var t=Group(parent,name).transform; t.localPosition=local; return t;
            }
            Transform Shape(Transform parent,string name,PrimitiveType type,Vector3 position,Vector3 size,Material mat)
            {
                var o=GameObject.CreatePrimitive(type); o.name=name;
                Object.DestroyImmediate(o.GetComponent<Collider>());
                o.transform.SetParent(parent,false); o.transform.localPosition=position; o.transform.localScale=size;
                var visual=o.GetComponent<Renderer>(); visual.sharedMaterial=mat; visual.shadowCastingMode=ShadowCastingMode.Off;
                return o.transform;
            }
            Transform Disc(Transform parent,string name,float y,float diameter,float height,Material mat)
                => Shape(parent,name,PrimitiveType.Cylinder,Vector3.up*y,new Vector3(diameter,height*.5f,diameter),mat);
            d.cottonStation=Anchor(root,"CottonTransfer",new Vector3(.156f,0,0));
            Disc(d.cottonStation,"Pedestal",.012f,.071f,.024f,metal);
            Disc(d.cottonStation,"Pad",.026f,.064f,.004f,ink);
            d.cottonHome=Anchor(d.cottonStation,"CottonHome",new Vector3(0,.04f,0));
            d.cotton=Shape(d.cottonStation,"CottonBall",PrimitiveType.Sphere,d.cottonHome.localPosition,Vector3.one*.024f,white);
            d.targetDish=Anchor(d.cottonStation,"TargetDish",Vector3.zero);
            Disc(d.targetDish,"Base",-.007f,.146f,.012f,metal);
            Disc(d.targetDish,"Tray",-.001f,.134f,.002f,ink);
            d.dishRing=Disc(d.targetDish,"DropRing",.001f,.14f,.002f,d.targetMaterial).GetComponent<Renderer>();
            d.dishRing.GetComponent<MeshFilter>().sharedMesh=hall.PracticeTool.slotRenderer.GetComponent<MeshFilter>().sharedMesh;
            d.dishRing.transform.localScale=new Vector3(.143f,.003f,.143f);
            d.cottonStation.gameObject.SetActive(false);

            d.cutStation=Anchor(root,"ThreadCutting",Vector3.zero);
            Shape(d.cutStation,"Base",PrimitiveType.Cube,new Vector3(.056f,.007f,0),new Vector3(.18f,.014f,.085f),metal);
            Shape(d.cutStation,"Post",PrimitiveType.Cylinder,new Vector3(.12f,.122f,0),new Vector3(.014f,.114f,.014f),ink);
            Shape(d.cutStation,"Arm",PrimitiveType.Cube,new Vector3(.059f,.235f,0),new Vector3(.148f,.014f,.024f),metal);
            d.upperStrand=Anchor(d.cutStation,"UpperStrand",Vector3.up*.228f);
            d.lowerStrand=Anchor(d.cutStation,"LowerStrand",Vector3.up*.014f);
            Disc(d.upperStrand,"Thread",-.0535f,.0045f,.107f,white);
            Disc(d.lowerStrand,"Thread",.0535f,.0045f,.107f,white);
            d.cutMark=Disc(d.cutStation,"CutHere",.121f,.008f,.044f,d.targetMaterial);
            d.cutBand=d.cutMark.GetComponent<Renderer>();
            d.cutStation.gameObject.SetActive(false);
            PositionDrills(d);
        }
        static void PositionDrills(InstrumentDrills d)
        {
            // Fit between the existing forceps and scissors labels on the near edge.
            float y=d.hall.PracticeTool.slotRenderer.transform.position.y;
            d.cottonStation.parent.position=new Vector3(0,y,.46f);
            d.targetDish.localPosition=new Vector3(.269f,.013f,0);
            d.cutStation.localPosition=new Vector3(.396f,0,0);
        }

        static void ConfigureCaseBoard(Scene scene)
        {
            var summary=Find(scene,"CaseSummary");
            if(summary) summary.GetComponent<Text>().text="成人 · 单发 · 局麻教学病例\n\n术前准备 → 切除\n关闭创口 → 术后照护\n\n医学文案待审核\n详情见主面板“认识病例”";
        }
        static void FixMaterials()
        {
            var notes=new List<string>();
            const string textures="Assets/_Project/art/VRProjects/OperatingRoom/Textures/";
            foreach(string guid in AssetDatabase.FindAssets("t:Material",new[]{"Assets/_Project/art/VRProjects/OperatingRoom/Material_Instances"}))
            {
                var m=AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid)); if(!m || !m.HasProperty("_BumpMap")) continue;
                string old=AssetDatabase.GetAssetPath(m.GetTexture("_BumpMap"));
                if(!old.EndsWith("_BaseColor.png",StringComparison.OrdinalIgnoreCase)) continue;
                string prefix=Path.GetFileNameWithoutExtension(old).Replace("_BaseColor","");
                var color=AssetDatabase.LoadAssetAtPath<Texture2D>(textures+prefix+"_BaseColor.png");
                var normal=AssetDatabase.LoadAssetAtPath<Texture2D>(textures+prefix+"_Normal.png");
                if(!color || !normal) { notes.Add("待补贴图："+m.name); continue; }
                var normalImport=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal));
                if(normalImport.textureType!=TextureImporterType.NormalMap) { normalImport.textureType=TextureImporterType.NormalMap; normalImport.SaveAndReimport(); }
                m.SetTexture("_BaseMap",color); m.SetTexture("_MainTex",color); m.SetTexture("_BumpMap",normal); m.EnableKeyword("_NORMALMAP");
                // Source ORM uses R=occlusion, G=roughness, B=metallic; URP reads a different channel layout.
                var orm=AssetDatabase.LoadAssetAtPath<Texture2D>(textures+prefix+"_OcclusionRoughnessMetallic.png");
                if(orm)
                {
                    string sourcePath=AssetDatabase.GetAssetPath(orm); var importer=(TextureImporter)AssetImporter.GetAtPath(sourcePath);
                    bool readable=importer.isReadable; int max=importer.maxTextureSize; bool srgb=importer.sRGBTexture;
                    try
                    {
                        importer.isReadable=true; importer.maxTextureSize=1024; importer.sRGBTexture=false; importer.SaveAndReimport(); orm=AssetDatabase.LoadAssetAtPath<Texture2D>(sourcePath);
                        var pixels=orm.GetPixels32();
                        for(int i=0;i<pixels.Length;i++) { var p=pixels[i]; pixels[i]=new Color32(p.b,p.r,0,(byte)(255-p.g)); }
                        var mask=new Texture2D(orm.width,orm.height,TextureFormat.RGBA32,false,true); mask.SetPixels32(pixels); mask.Apply();
                        string path="Assets/_Project/Materials/HallFeatures/"+prefix+"_URP_Mask.png"; File.WriteAllBytes(path,mask.EncodeToPNG()); Object.DestroyImmediate(mask); AssetDatabase.ImportAsset(path);
                        var mi=(TextureImporter)AssetImporter.GetAtPath(path); mi.sRGBTexture=false; mi.maxTextureSize=1024; mi.SaveAndReimport();
                        var packed=AssetDatabase.LoadAssetAtPath<Texture2D>(path); m.SetTexture("_MetallicGlossMap",packed); m.SetTexture("_OcclusionMap",packed); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.EnableKeyword("_OCCLUSIONMAP"); m.SetFloat("_Smoothness",1); m.SetFloat("_OcclusionStrength",.5f);
                    }
                    finally { importer.isReadable=readable; importer.maxTextureSize=max; importer.sRGBTexture=srgb; importer.SaveAndReimport(); }
                }
                EditorUtility.SetDirty(m); notes.Add("已修正："+m.name+" → "+prefix);
            }
            File.WriteAllLines(Work+"/material-fixes.txt",notes);
        }

        [MenuItem("ShuQi/Learning Hall/Validate Configuration")]
        public static void Validate()
        {
            var reports=new List<string>();
            var setup=EditorSceneManager.GetSceneManagerSetup();
            try
            {
                foreach(string path in QuestEnvironmentSetup.TrainingScenes)
                {
                    var name=Path.GetFileNameWithoutExtension(path);
                    var scene=SceneManager.GetSceneByPath(path); bool opened=!scene.isLoaded;
                    if(opened) scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);
                    var rig=Find(scene,"QuestRig"); Require(rig,"Rig missing: "+name);
                    Require(rig.GetComponentsInChildren<HallRigUI>(true).Length==1,"UI rig missing/duplicated: "+name);
                    Require(rig.GetComponentsInChildren<EventSystem>(true).Length==1,"EventSystem missing/duplicated: "+name);
                    Require(rig.GetComponentsInChildren<HandDistanceGrabber>(true).Length==0,"Distance grabbing was introduced");
                    Require(rig.GetComponentsInChildren<Hand>(true).Length==2,"Hand models missing");
                    var pointer=rig.GetComponentInChildren<FingertipUIPointer>(true);
                    Require(pointer && pointer.finger && !pointer.useSmoothing,"Hand UI ray missing: "+name);
                    foreach(var hand in rig.GetComponentsInChildren<Hand>(true))
                    {
                        Require(hand.grabType==GrabType.GrabbableToHand,"Tabletop pickup must bring the item to the hand: "+name+" / "+hand.name);
                        var index=hand.fingers.Single(f=>f.fingerType==FingerEnum.index);
                        Require(!index.isMissingReferences && Vector3.Distance(index.tip.position,index.distalJoint.position)>.001f,"Index fingertip setup invalid: "+hand.name);
                        Require(index.IsPoseSaved(FingerPoseEnum.Open) && index.poseData[(int)FingerPoseEnum.Open].poseRelativeMatrix.Length==4,"Open index pose missing: "+hand.name);
                    }
                    if(name=="学习大厅")
                    {
                        var hall=Find(scene,"LearningHallFeatures").GetComponent<LearningHallController>(); Require(hall && hall.tools.Length==3,"Hall configuration missing");
                        var drills=hall.drills;
                        Require(drills && drills.hall==hall && drills.tabs.Length==4 && drills.tabs.All(b=>b && b.GetComponentInChildren<Text>(true)) && drills.startLabel,"Drill tabs missing");
                        Require(drills.cotton && drills.targetDish && drills.dishRing && drills.cottonHome && drills.cutMark && drills.upperStrand && drills.lowerStrand && drills.cutBand && drills.targetMaterial && drills.readyMaterial,"Drill props missing");
                        Require(drills.cottonStation.IsChildOf(hall.bench) && drills.cutStation.IsChildOf(hall.bench) && !drills.cottonStation.gameObject.activeSelf && !drills.cutStation.gameObject.activeSelf,"Invalid drill bench");
                        reports.Add("PASS four practice tabs, transfer and cut targets attached to the bench");
                        Require(hall.uiRoot.Find("Background").GetComponent<Image>().raycastTarget,"Hall panel does not receive rays");
                        foreach(var tool in hall.tools.Skip(1))
                        {
                            Require(tool.jaws && tool.jaws.sharedMesh && tool.jaws.sharedMesh.blendShapeCount==1,"Missing moving jaws: "+tool.name);
                            Require(tool.GetComponentsInChildren<Renderer>().Count(r=>r.enabled)==1,"Duplicate tool geometry: "+tool.name);
                            Require(Vector3.Distance(tool.GetComponent<BoxCollider>().bounds.center,tool.jaws.bounds.center)<.003f,"Grab collider offset: "+tool.name);
                        }
                        var assembly=hall.tools[0].GetComponent<ScalpelAssembly>();
                        Require(assembly && assembly.blade && assembly.bladeHome && assembly.socket && assembly.socket.onlyAllows.SequenceEqual(new[]{assembly.blade}),"Scalpel assembly references incomplete");
                        Require(assembly.socket.forcePlace && assembly.socket.forceHandRelease && assembly.socket.heldPlaceOnly && assembly.socket.disableRigidbodyOnPlace && assembly.socket.disableGrabOnPlace,"Scalpel snap/lock configuration invalid");
                        Require(!assembly.blade.transform.IsChildOf(assembly.handle.transform) && assembly.blade.GetComponent<Rigidbody>() && assembly.blade.GetComponent<BoxCollider>(),"Detached blade physics incomplete");
                        foreach(var tool in hall.tools)
                        {
                            Require(tool && tool.home && tool.GetComponent<Rigidbody>() && tool.GetComponent<Grabbable>(),"Tool interaction incomplete");
                            Require(!tool.GetComponentsInChildren<MeshCollider>(true).Any(c=>!c.convex),"Dynamic concave mesh on "+tool.name);
                            reports.Add(tool.toolName+" | position="+tool.transform.position+" | collider="+tool.GetComponent<BoxCollider>().size);
                        }
                        var buttons=hall.uiRoot.GetComponentsInChildren<Button>(true);
                        foreach(string required in new[]{"ModeGuided","ModeIndependent","StartSurgery","OpenCase","OpenCalibration","OpenPractice","OpenReview","StartPractice","ResetTools","DetailBack","RetryFullCase"})
                            Require(buttons.Count(b=>b.name==required)==1,"Hall button missing or duplicated: "+required);
                    }
                    if(name=="复诊室")
                    {
                        var root=Find(scene,"FollowupRoomRoot");
                        Require(root && root.GetComponent<FollowupVisit>(),"Missing S59 controller");
                        foreach(string id in new[]{"Spawn_Followup","Spawn_BackReview","FollowupCanvas","SimulatedPathologyReport",
                            "ActionCard_0","ActionCard_1","ActionCard_2","ActionLabel_0","ActionLabel_1","ActionLabel_2",
                            "CarePlanLabel","ExaminationLabel","ReportFields","PostopPatch_PrimitivePlaceholder","WoundReviewMarker"})
                            Require(Find(scene,id),"Missing followup item "+id);
                    }
                    if(name=="小手术操作室")
                    {
                        var intakeObj=Find(scene,"ProcedureIntake");
                        Require(intakeObj,"ProcedureIntake missing");
                        var intake=intakeObj.GetComponent<ProcedureIntake>();
                        Require(intake && intake.postop!=null && intake.hygieneStand && intake.exitStand && intake.chartStand &&
                            intake.hygieneStand.name=="Spawn_HandHygiene" && intake.exitStand.name=="Spawn_Exit" &&
                            intake.chartStand.name=="Spawn_Chart","Missing or mismatched S48–S58 stations");
                        Require(intake.gloveMesh && intake.gloveMaterial && intake.gloveMaterial.GetTexture("_BumpMap"),"Missing T04 glove mesh, material or normal map");
                        foreach(var hand in rig.GetComponentsInChildren<Hand>(true))
                        {
                            var skin=hand.transform.Find("Pivot/HAND/Model")?.GetComponent<SkinnedMeshRenderer>();
                            Require(skin && skin.sharedMesh && skin.bones.Length==17 &&
                                skin.sharedMesh.bindposes.SequenceEqual(intake.gloveMesh.bindposes),"T04 binding mismatch: "+hand.name);
                        }
                        Require(intake && intake.forcepsTrainingMesh && intake.forcepsTrainingMesh.blendShapeCount>0,"S19 forceps jaws missing");
                        Require(intake.field!=null && intake.field.Valid,"Invalid S19–S26 teaching settings");
                        Require(intake.excision!=null && intake.contactRing && PreopCheck.ValidStages(intake.excisionStages),"S27–S38 stage prefab incomplete");
                        Require(intake.closure!=null && intake.closure.Valid && intake.scissorsTrainingMesh && intake.scissorsTrainingMesh.blendShapeCount==1,"S39–S47 closure configuration incomplete");
                        foreach(string tool in new[]{"SM_OPR_Needle_Holder_01","StitchesNeedle","SM_OPR_Surgical_Scissors_01"})
                            Require(Find(scene,tool),"Missing closure tool "+tool);
                        foreach(string id in new[]{"SM_OPR_Scalpel_Handle_01","SM_OPR_Scalpel_01","SpecimenContainer_PrimitivePlaceholder","SpecimenLid","SpecimenLabel_PrimitivePlaceholder"})
                            Require(Find(scene,id),"Missing excision prop "+id);
                        foreach(string id in new[]{"SharpsSlot","SharpsLid","SharpsContainer_PrimitivePlaceholder","Syringe_PrimitivePlaceholder","Plunger","Needle"})
                            Require(Find(scene,id),"Missing operative prop "+id);
                        Require(intake && intake.rig && intake.panel && intake.band && intake.wristButton && intake.actions!=null && intake.actions.Length>=3,"ProcedureIntake references incomplete");
                        if(intake.preop)
                        {
                            Require(intake.preop.cards!=null && intake.preop.cards.Length>=3,"PreopCheck requires at least 3 S07 history cards");
                            if(intake.preop.patientReferenceRoot)
                            {
                                var p=intake.preop;
                                Require(Vector3.Distance(p.patientReferenceRoot.lossyScale,Vector3.one)<.001f && p.operationSiteRoot && Vector3.Distance(p.operationSiteRoot.lossyScale,Vector3.one)<.001f,"Patient reference/site root is non-uniformly scaled");
                                Require(intake.band.IsChildOf(p.patientReferenceRoot),"PatientWristband does not share PatientReferenceRoot");
                                Require(p.incisionAnchor && p.lipomaAnchor && p.closureAnchor && p.dressingAnchor
                                    && p.incisionAnchor.IsChildOf(p.operationSiteRoot) && p.lipomaAnchor.IsChildOf(p.operationSiteRoot)
                                    && Vector3.Distance(p.incisionAnchor.localPosition,p.closureAnchor.localPosition)>.005f,"Operation state anchors not calibrated under OperationSiteRoot");
                                Require(p.markerPen && p.markerPen.penTip && p.markerPen.GetComponent<Rigidbody>() && p.markerPen.GetComponent<Grabbable>(),"TeachingMarkerPen setup incomplete");
                                Require(p.inkTrail && !p.inkTrail.useWorldSpace && p.inkTrail.transform.IsChildOf(p.operationSiteRoot),"Surface ink trail is not bound to OperationSiteRoot local space");
                                if(p.headSupportSocket)
                                {
                                    Require(p.limbSupportSocket && p.privacyCoverSocket
                                        && p.headSupportSocket.transform.IsChildOf(p.patientReferenceRoot)
                                        && p.limbSupportSocket.transform.IsChildOf(p.patientReferenceRoot)
                                        && p.privacyCoverSocket.transform.IsChildOf(p.patientReferenceRoot),"S10 PlacePoint sockets not parented to PatientReferenceRoot");
                                    Require(p.headSupport && p.limbSupport && p.foldedPrivacyCover
                                        && p.lowerBodyCoverExpanded && p.lowerBodyCoverExpanded.transform.IsChildOf(p.patientReferenceRoot),"S10 supports or privacy cover incomplete");
                                    if(p.lightHeadPivot)
                                    {
                                        Require(p.surgicalBed && p.lipomaAnchor && p.surgicalSpotLight && p.instrumentReachTarget && p.handoffReachTarget,"S11 automatic light target, bed or reach targets incomplete");
                                        if(p.preparationArea)
                                        {
                                            Require(p.preparationStand && p.preparedSupplyPack && p.preparationReadyBeacon
                                                && !p.preparedSupplyPack.activeSelf && !p.preparationReadyBeacon.activeSelf,"S12 preparation area unlock rig invalid");
                                        }
                                    }
                                }
                            }
                        }
                    }
                    foreach(var root in scene.GetRootGameObjects()) foreach(var t in root.GetComponentsInChildren<Transform>(true)) Require(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)==0,"Missing script "+t.name);
                    reports.Add("PASS "+name+" shared UI, hand models, no distance grab, no missing scripts");
                    if(opened) EditorSceneManager.CloseScene(scene,true);
                }
            }
            finally { }
            File.WriteAllLines(Work+"/scene-validation.txt",reports);
        }
        static void ExportViews()
        {
            var scene=SceneManager.GetSceneByPath(ScenePath); if(!scene.isLoaded) scene=EditorSceneManager.OpenScene(ScenePath);
            var camera=new GameObject("Temporary Hall Preview").AddComponent<Camera>(); SceneManager.MoveGameObjectToScene(camera.gameObject,scene);
            camera.transform.position=new Vector3(0,1.65f,-.65f); camera.transform.rotation=Quaternion.identity; camera.fieldOfView=78; camera.nearClipPlane=.04f; camera.farClipPlane=20;
            var target=new RenderTexture(1440,1000,24); var texture=new Texture2D(1440,1000,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target; camera.Render(); var old=RenderTexture.active; RenderTexture.active=target;
                texture.ReadPixels(new Rect(0,0,1440,1000),0,0); texture.Apply(); RenderTexture.active=old;
                File.WriteAllBytes(Work+"/hall-configured-view.png",texture.EncodeToPNG());
                camera.transform.position=new Vector3(.1f,1.85f,-.3f); camera.transform.LookAt(new Vector3(.1f,.93f,.65f)); camera.fieldOfView=56;
                camera.Render(); RenderTexture.active=target;
                texture.ReadPixels(new Rect(0,0,1440,1000),0,0); texture.Apply(); RenderTexture.active=old;
                File.WriteAllBytes(Work+"/placement-rings-view.png",texture.EncodeToPNG());
            }
            finally { camera.targetTexture=null; Object.DestroyImmediate(camera.gameObject); Object.DestroyImmediate(texture); Object.DestroyImmediate(target); }
        }
        static int UIBlockingMask() => ~LayerMask.GetMask("Hand","HandPlayer","Grabbing","Ignore Raycast");
        static void FinishMaterials()
        {
            foreach(string guid in AssetDatabase.FindAssets("t:Material",new[]{"Assets/_Project/art/VRProjects/OperatingRoom/Material_Instances"}))
            {
                var material=AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if(!material || !material.HasProperty("_MetallicGlossMap")) continue;
                if(!AssetDatabase.GetAssetPath(material.GetTexture("_MetallicGlossMap")).Contains("HallFeatures/")) continue;
                material.SetTexture("_MetallicGlossMap",null); material.DisableKeyword("_METALLICSPECGLOSSMAP");
                material.SetFloat("_Metallic",material.name.Contains("Surgical_Set")?.45f:.12f);
                material.SetFloat("_Smoothness",material.name.Contains("Glass")?.65f:.35f);
                EditorUtility.SetDirty(material);
            }
            AssetDatabase.SaveAssets(); ExportViews();
        }
        static void Polish()
        {
            var active=SceneManager.GetActiveScene();
            if(active.isDirty) Require(EditorSceneManager.SaveScene(active),"Save current edits before polish");
            var rig=PrefabUtility.LoadPrefabContents(RigPath);
            try
            {
                foreach(var ray in rig.GetComponentsInChildren<GraphicRaycaster>(true)) ray.blockingMask=UIBlockingMask();
                PrefabUtility.SaveAsPrefabAsset(rig,RigPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(rig); }
            string original=active.path;
            var reports=new List<string>();
            try
            {
                foreach(string scenePath in QuestEnvironmentSetup.TrainingScenes)
                {
                    var name=Path.GetFileNameWithoutExtension(scenePath);
                    var scene=EditorSceneManager.OpenScene(scenePath,OpenSceneMode.Single);
                    foreach(var root in scene.GetRootGameObjects()) foreach(var ray in root.GetComponentsInChildren<GraphicRaycaster>(true)) ray.blockingMask=UIBlockingMask();
                    var existing=Find(scene,"RoomBakedReflection");
                    var probe=existing?existing.GetComponent<ReflectionProbe>():new GameObject("RoomBakedReflection").AddComponent<ReflectionProbe>();
                    probe.transform.position=new Vector3(0,1.45f,.2f); probe.size=new Vector3(18,5,18); probe.center=Vector3.zero;
                    probe.mode=ReflectionProbeMode.Baked; probe.resolution=128; probe.intensity=1; probe.boxProjection=true;
                    probe.clearFlags=ReflectionProbeClearFlags.SolidColor; probe.backgroundColor=new Color(.7f,.75f,.78f); probe.cullingMask=UIBlockingMask() & ~(1<<5); probe.nearClipPlane=.1f; probe.farClipPlane=25;
                    string path="Assets/_Project/Settings/"+name+"_Reflection.exr";
                    Require(Lightmapping.BakeReflectionProbe(probe,path),"Reflection bake failed: "+name);
                    AssetDatabase.ImportAsset(path); probe.bakedTexture=AssetDatabase.LoadAssetAtPath<Texture>(path);
                    Require(probe.bakedTexture,"Reflection texture missing: "+name);
                    EditorSceneManager.MarkSceneDirty(scene); Require(EditorSceneManager.SaveScene(scene),"Save failed: "+name);
                    reports.Add(name+" UI ignores hand/player colliders; baked reflection 128px");
                }
            }
            finally { EditorSceneManager.OpenScene(string.IsNullOrEmpty(original)?ScenePath:original); }
            AssetDatabase.SaveAssets(); File.WriteAllLines(Work+"/polish-result.txt",reports); ExportViews();
        }
    }
}
