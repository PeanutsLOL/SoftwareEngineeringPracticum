using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object=UnityEngine.Object;
public static class CanyonBuild {
 const string A="Assets/Canyon/", E=A+"Editor/", D=A+"Generated/";
 [Serializable] public class Item {
  public int offset,count,tris,mat;
  public int[] levels;
  public string name,kind,tex,normal;
  public float[] p,size,scale,color;
  public float angle,closed,cut;
 }
 [Serializable] public class Data {
  public Item[] meshes,materials,instances,boxes,gates,route,sites;
  public float[] ground,camera,forward,sun;
 }
 static Vector3 V(float[] p)=>new Vector3(p[0],p[1],p[2]);
 static GameObject Node(string name, Transform parent=null){
  var o=new GameObject(name);o.transform.SetParent(parent,false);return o;
 }
 static void Place(Transform t,Item i){
  t.localPosition=V(i.p);t.localRotation=Quaternion.Euler(0,i.angle,0);
  if(i.scale!=null && i.scale.Length==3)t.localScale=V(i.scale);
 }
 static Texture2D Tex(string id,bool normal=false){
  string path=A+"Maps/"+id+".png";var ti=AssetImporter.GetAtPath(path) as TextureImporter;
  if(!ti)throw new Exception(path);
  ti.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
  ti.sRGBTexture=!normal;ti.mipmapEnabled=true;ti.isReadable=false;
  ti.maxTextureSize=2048;ti.textureCompression=TextureImporterCompression.Compressed;
  if(id=="Firs"||id=="Leaves"){ti.alphaIsTransparency=true;ti.mipMapsPreserveCoverage=true;ti.alphaTestReferenceValue=id=="Firs"?.36f:.29f;}
  ti.SaveAndReimport();return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
 }
 static Mesh ReadMesh(Item m,BinaryReader br,int id){
  br.BaseStream.Position=m.offset;var p=new Vector3[m.count];var n=new Vector3[m.count];var uv=new Vector2[m.count];var col=new Color32[m.count];
  for(int j=0;j<m.count;j++){
   float x=br.ReadSingle(),y=br.ReadSingle(),z=br.ReadSingle();p[j]=new Vector3(x,z,y);
   x=br.ReadSingle();y=br.ReadSingle();z=br.ReadSingle();n[j]=new Vector3(x,z,y).normalized;
   uv[j]=new Vector2(br.ReadSingle(),br.ReadSingle());
   col[j]=new Color(br.ReadSingle(),br.ReadSingle(),br.ReadSingle(),1);
  }
  var idx=new int[m.tris*3];for(int j=0;j<idx.Length;j+=3){idx[j]=br.ReadInt32();idx[j+2]=br.ReadInt32();idx[j+1]=br.ReadInt32();}
  var mesh=new Mesh{name="SM_"+id.ToString("D3")};
  if(m.count>65535)mesh.indexFormat=IndexFormat.UInt32;
  mesh.vertices=p;mesh.normals=n;mesh.colors32=col;mesh.uv=uv;mesh.triangles=idx;mesh.RecalculateTangents();mesh.RecalculateBounds();
  AssetDatabase.CreateAsset(mesh,D+mesh.name+".asset");return mesh;
 }
 public static void Grade(){
   void Tone(string id,float r,float g,float b,float glow=0){
    var m=AssetDatabase.LoadAssetAtPath<Material>(D+"MAT_"+id+".mat");
    m.SetVector("_Tint",new Vector4(r,g,b,1));m.SetFloat("_Glow",glow);
    if(id=="Ground")m.SetFloat("_Soil",1);
    EditorUtility.SetDirty(m);AssetDatabase.SaveAssetIfDirty(m);
   }
   Tone("Pavers",.415f,.417f,.373f);
   Tone("Ground",1.2f,.962f,.88f);
   Tone("Oak",.69f,.71f,.705f);Tone("A04",.305f,.404f,.385f);
   Tone("Leaves",1.29f,1.33f,1.18f,.09f);
   Tone("Fire",1,.26f,.033f,3.7f);
   Tone("Firs",.79f,.91f,1.06f,.6f);
   Tone("B01",.545f,.595f,.62f);Tone("B02",.54f,.575f,.59f);
   var go=PrefabUtility.LoadPrefabContents(D+"Canyon.prefab");
   try{
    var fir=go.transform.Find("Environment/34_11_Firs");
    if(fir)fir.localPosition=new Vector3(4.45f,0,6.65f);
    PrefabUtility.SaveAsPrefabAsset(go,D+"Canyon.prefab");
   }finally{PrefabUtility.UnloadPrefabContents(go);}
 }

 [MenuItem("Tools/Canyon/Build P05 Prefab")]
 public static void Run(){
  if(AssetDatabase.IsValidFolder(D.TrimEnd('/')))throw new Exception("Canyon/Generated already exists. Preserve it before rebuilding.");
  var shader=Shader.Find("Canyon/StoneAndLeaf");
  if(!shader||ShaderUtil.ShaderHasError(shader))throw new Exception("Check URP shader compilation first.");
  var data=JsonUtility.FromJson<Data>(File.ReadAllText(E+"Scene.json"));
  
  var prev=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
  var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive); UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
  try{
   AssetDatabase.CreateFolder(A.TrimEnd('/'),"Generated");
   var mat=new List<Material>();var meshes=new List<Mesh>();
   foreach(var a in data.materials){
    var m=new Material(shader){name="MAT_"+a.name,enableInstancing=true};
    if(!string.IsNullOrEmpty(a.tex))m.SetTexture("_BaseMap",Tex(a.tex));
    if(!string.IsNullOrEmpty(a.normal)){m.SetTexture("_NormalTex",Tex(a.normal,true));m.EnableKeyword("_CANYON_NORMAL");}
    m.SetVector("_Tint",new Vector4(a.color[0],a.color[1],a.color[2],1));
    m.SetFloat("_Cutoff",a.cut);if(a.cut>0){m.EnableKeyword("_ALPHATEST_ON");m.renderQueue=2450;}
    m.SetFloat("_Glow",a.name=="Fire"?2.1f:0);
    AssetDatabase.CreateAsset(m,D+m.name+".mat");mat.Add(m);
   }
   using(var br=new BinaryReader(File.OpenRead(E+"Canyon.bytes")))for(int i=0;i<data.meshes.Length;i++)meshes.Add(ReadMesh(data.meshes[i],br,i));
   var root=Node("Fantasy_Canyon_Gate");var geo=Node("Environment",root.transform);var col=Node("Collision",root.transform);
   var hinges=new Dictionary<string,Transform>();
   foreach(var g in data.gates){
    var t=Node(g.name,root.transform).transform;Place(t,g);hinges.Add(g.name,t);
    var c=t.gameObject.AddComponent<BoxCollider>();c.size=new Vector3(1.89f,3.55f,.26f);c.center=new Vector3(g.name=="Hinge_W"?.945f:-.945f,1.78f,0);
   }
   foreach(var a in data.instances){
    bool gate=a.kind=="gate";var node=Node(a.name,gate?hinges[a.name.Substring(0,7)]:geo.transform);if(!gate)Place(node.transform,a);
    var levels=new List<Renderer>();
    for(int j=0;j<a.levels.Length;j++){
     int id=a.levels[j];var child=Node("Detail"+j,node.transform);child.AddComponent<MeshFilter>().sharedMesh=meshes[id];var mr=child.AddComponent<MeshRenderer>();mr.sharedMaterial=mat[data.meshes[id].mat];
     if(a.kind=="detail"||a.name.StartsWith("34_")||a.name.Contains("Abyss"))mr.shadowCastingMode=ShadowCastingMode.Off;
     levels.Add(mr);
    }
    if(levels.Count==3){
     var group=node.AddComponent<LODGroup>();var b=levels[0].bounds;
     for(int j=1;j<3;j++)b.Encapsulate(levels[j].bounds);
     float scale=Mathf.Max(node.transform.lossyScale.x,node.transform.lossyScale.y,node.transform.lossyScale.z);
     float size=Mathf.Max(.05f,b.size.x,b.size.y,b.size.z);
     float near=Mathf.Min(.99f,size/17f*QualitySettings.lodBias),mid=Mathf.Min(.73f,size/39f*QualitySettings.lodBias);
     group.SetLODs(new[]{new LOD(near,new[]{levels[0]}),new LOD(mid,new[]{levels[1]}),new LOD(0,new[]{levels[2]})});
     group.localReferencePoint=node.transform.InverseTransformPoint(b.center);group.size=size/scale;
    }
   }
   foreach(var a in data.boxes){var o=Node(a.name,col.transform);Place(o.transform,a);o.AddComponent<BoxCollider>().size=V(a.size);}
   var ground=new Mesh{name="COL_Ground"};var v=new Vector3[data.ground.Length/3];var tr=new int[v.Length];
   for(int i=0;i<v.Length;i++){v[i]=new Vector3(data.ground[i*3],data.ground[i*3+1],data.ground[i*3+2]);tr[i]=i;}
   ground.vertices=v;ground.triangles=tr;AssetDatabase.CreateAsset(ground,D+"COL_Ground.asset");col.AddComponent<MeshCollider>().sharedMesh=ground;
   var path=Node("Route",root.transform);int k=0;foreach(var a in data.route)Node("Waypoint_"+(k++).ToString("D2"),path.transform).transform.localPosition=V(a.p);
   var sites=Node("Sites",root.transform);k=0;foreach(var a in data.sites){var o=Node("Site_"+(k++),sites.transform);o.transform.localPosition=V(a.p);var c=o.AddComponent<BoxCollider>();c.size=new Vector3(1.86f,.1f,1.86f);c.isTrigger=true;}
   if(!PrefabUtility.SaveAsPrefabAsset(root,D+"Canyon.prefab"))throw new Exception("Prefab save failed");
   Object.DestroyImmediate(root);Grade();root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(D+"Canyon.prefab"));
   var cam=Node("GameView").AddComponent<Camera>();cam.transform.position=V(data.camera)+V(data.forward)*48f;cam.tag="MainCamera";cam.gameObject.AddComponent<AudioListener>();cam.transform.forward=V(data.forward);cam.orthographic=true;cam.orthographicSize=12.9375f;cam.farClipPlane=260;
   var sun=Node("Sun").AddComponent<Light>();sun.type=LightType.Directional;sun.transform.forward=V(data.sun);sun.shadows=LightShadows.Soft;sun.intensity=2.25f;sun.color=new Color(1,.96f,.88f);
   if(!EditorSceneManager.SaveScene(scene,D+"CanyonReview.unity"))throw new Exception("Scene save failed");
   Debug.Log("Canyon P05 OK: "+meshes.Count+" meshes / "+root.GetComponentsInChildren<LODGroup>().Length+" LOD groups");
  }finally{UnityEngine.SceneManagement.SceneManager.SetActiveScene(prev);EditorSceneManager.CloseScene(scene,true);}
 }
}



