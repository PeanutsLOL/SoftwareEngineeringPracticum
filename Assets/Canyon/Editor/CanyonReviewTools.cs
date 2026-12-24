using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using System.IO;
using System.Linq;
using System;
using Object=UnityEngine.Object;
public static class CanyonReviewTools {
 const string D="Assets/Canyon/Generated/", F=D+"CanyonReview.unity";
 [MenuItem("Tools/Canyon/Check Scene and Render")]
 public static void Review(){
  var prev=SceneManager.GetActiveScene();
  var existing=SceneManager.GetSceneByPath(F);
  if(existing.isLoaded){Debug.LogWarning("Review scene already loaded");return;}
  var scene=EditorSceneManager.OpenScene(F,OpenSceneMode.Additive);
  var asyncOld=ShaderUtil.allowAsyncCompilation;
  try{
   ShaderUtil.allowAsyncCompilation=false;
   SceneManager.SetActiveScene(scene);
   var roots=scene.GetRootGameObjects();
   var root=roots.First(o=>o.transform.Find("Route")!=null);
   var cam=roots.First(o=>o.name=="GameView").GetComponent<Camera>();
   var groups=root.GetComponentsInChildren<LODGroup>();
   var renderers=root.GetComponentsInChildren<MeshRenderer>();
   var cols=root.GetComponentsInChildren<Collider>();
   var floor=cols.Where(o=>o is MeshCollider||o.name=="Bridge").ToArray();
   var obstacles=cols.Where(o=>!o.isTrigger&&!floor.Contains(o)).ToArray();
   int blocked=0,gaps=0,route=0,sites=0;
   Physics.SyncTransforms();
   void Probe(Vector3 p){
    var ray=new Ray(p+Vector3.up*3,Vector3.down);
    if(!floor.Any(o=>o.Raycast(ray,out _,3.15f)))gaps++;
    if(obstacles.Any(o=>o.Raycast(ray,out _,3.15f)||Vector3.Distance(o.ClosestPoint(p+Vector3.up),p+Vector3.up)<.0001f))blocked++;
   }
   var path=root.transform.Find("Route");
   for(int j=1;j<path.childCount;j++){
    var a=path.GetChild(j-1).position;var b=path.GetChild(j).position;
    var side=Vector3.Cross(Vector3.up,(b-a).normalized);
    for(int i=0;i<=40;i++)for(int k=-1;k<=1;k++){Probe(Vector3.Lerp(a,b,i/40f)+k*1.15f*side);route++;}
   }
   foreach(Transform tr in root.transform.Find("Sites"))for(int j=0;j<64;j++)foreach(float r in new[]{0f,.3f,.6f,.9f,1.15f,1.35f}){
    Probe(tr.position+Quaternion.Euler(0,j*360f/64,0)*Vector3.right*r);sites++;
   }
   var hinges=new[]{root.transform.Find("Hinge_W"),root.transform.Find("Hinge_E")};
   var rot=hinges.Select(h=>h.localRotation).ToArray();
   foreach(var h in hinges)h.localRotation=Quaternion.Euler(0,33.80451f,0);
   Physics.SyncTransforms();
   int seal=0;
   for(int i=1;i<100;i++){
    var pt=Vector3.Lerp(hinges[0].position,hinges[1].position,i/100f)+Vector3.up;
    if(hinges.Any(h=>Vector3.Distance(h.GetComponent<BoxCollider>().ClosestPoint(pt),pt)<.002f))seal++;
   }
   for(int i=0;i<2;i++)hinges[i].localRotation=rot[i];
   Physics.SyncTransforms();
   var start=cam.transform.position;var dir=cam.transform.rotation;var size=cam.orthographicSize;
   var rt=RenderTexture.GetTemporary(1600,900,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB,1);
   var old=RenderTexture.active;var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
   void Frame(string tag,Vector3 target,Vector3 offset,float width){
    if(width>0){cam.transform.position=target+offset;cam.transform.forward=-offset;cam.orthographicSize=width*9/32;}
    else{cam.transform.position=start;cam.transform.rotation=dir;cam.orthographicSize=size;}
    cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
    tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);tex.Apply();
    File.WriteAllBytes("Assets/Canyon/Editor/"+tag+".png",tex.EncodeToPNG());
   }
   try{
    Frame("UnityMain",Vector3.zero,Vector3.zero,0);
    Frame("UnityGate",new Vector3(7.3f,3.7f,11.2f),new Vector3(-9,5,-15),21);
    Frame("UnityBridge",new Vector3(11,-1,-16),new Vector3(-3,8,-13),19);
    Frame("UnityTrees",new Vector3(-16,3,-1),new Vector3(8,8,-13),15);
   }finally{cam.targetTexture=null;RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(tex);}
   var shader=Shader.Find("Canyon/StoneAndLeaf");
   var msg=$"Canyon QA LOD={groups.Length} badLOD={groups.Count(g=>g.lodCount!=3)} renderers={renderers.Length} missing={renderers.Count(x=>!x.sharedMaterial||!x.GetComponent<MeshFilter>().sharedMesh)} colliders={cols.Length} route={route} sites={sites} gaps={gaps} blocked={blocked} closed={seal}/99 shaderError={ShaderUtil.ShaderHasError(shader)}";
   Debug.Log(msg);File.WriteAllText("Assets/Canyon/Editor/QA.txt",msg);
  }finally{ShaderUtil.allowAsyncCompilation=asyncOld;SceneManager.SetActiveScene(prev);EditorSceneManager.CloseScene(scene,true);}
 }
}


