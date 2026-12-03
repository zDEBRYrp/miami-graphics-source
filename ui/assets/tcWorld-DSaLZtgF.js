var V=Object.defineProperty;var A=(u,t,e)=>t in u?V(u,t,{enumerable:!0,configurable:!0,writable:!0,value:e}):u[t]=e;var a=(u,t,e)=>A(u,typeof t!="symbol"?t+"":t,e);import{W as D,x as L,N as I,y as H,z as U,E as G,S as R,a as l,b as v,V as W,f as E,w as O,c as _,m as B,u as F,H as M,F as k,C as q}from"./three.module-C3HO_ieS.js";import{l as K}from"./roadsPlace-D7q0qEDw.js";import{bk as N,aD as j}from"./HomeScreen-CqRphTky.js";const $=.46630766,J=2*Math.atan($)*180/Math.PI,Q=new Set,X=6,Y=.2,Z=`
  {
    vec3 tr = vTcWorld - tcCam; float tdist = max(length(tr), 1e-3); vec3 tdir = tr / tdist;
    float dd = max(tdist - tcF[0].x, 0.);
    float hh = dd / tdist * tr.z; float xx = hh * tcF[2].z;
    float hf = abs(hh) > 0.01 ? (1. - exp(-xx)) / xx : 1.;
    float nearFar = 1. - exp(-dd * tcF[1].z);
    float od = min(hf * dd * tcF[1].w, 1.);
    float fogA = clamp((1. - min(exp(od), 1.)) * tcF[2].y, 0., 1.);
    float sunT = pow(clamp(dot(tdir, tcF[3].xyz), 0., 1.), tcF[3].w);
    float moonT = pow(clamp(dot(tdir, tcF[4].xyz), 0., 1.), tcF[4].w);
    vec3 far = mix(tcF[6].xyz, tcF[8].xyz, moonT); far = mix(far, tcF[5].xyz, sunT);
    vec3 fc = mix(tcF[7].xyz, far, nearFar);
    gl_FragColor.rgb = mix(gl_FragColor.rgb, fc, fogA);
  }`,tt=`
varying vec2 vUv;
void main() { vUv = uv; gl_Position = vec4(position.xy, 0., 1.); }`,et=`
precision highp float;
varying vec2 vUv;
uniform sampler2D hdrTex;
uniform float expMul;
uniform vec4 Filmic0, Filmic1, CorrHigh, ShiftLow; uniform vec2 DesatGamma;
uniform vec4 VigParams; uniform vec3 VigColor;
void main(){
  vec4 src = texture2D(hdrTex, vUv);
  float a = clamp(src.a, 0., 1.);
  if (a <= 0.001) { gl_FragColor = vec4(0.); return; }
  vec2 vq = vUv - 0.5;
  float vg = clamp(clamp(pow(max(1. - dot(vq, vq), 1e-6), VigParams.y) + VigParams.x, 0., 1.) * VigParams.z, 0., 1.);
  vec3 vig = vg*(1. - VigColor) + VigColor;
  vec3 c = max(src.rgb / a * vig * expMul, 0.);
  vec3 n = (Filmic0.x*c + Filmic1.x)*c + Filmic1.y;
  vec3 d = (Filmic0.x*c + Filmic0.y)*c + Filmic1.z;
  c = clamp((n/d - Filmic1.w) * Filmic0.z, 0., 1.);
  float l = dot(c, vec3(0.2125, 0.7154, 0.0721));
  c = DesatGamma.x*(c - l) + l;
  float t = clamp(l / ShiftLow.w, 0., 1.);
  vec3 tint = t*(CorrHigh.xyz - ShiftLow.xyz) + ShiftLow.xyz;
  vec3 c2 = c * tint;
  float cut = 1. - CorrHigh.w;
  float k = clamp((l - cut)/max(1. - cut, 0.01), 0., 1.);
  c = clamp(k*(c - c*tint) + c2, 0., 1.);
  c = min(pow(c, vec3(DesatGamma.y)), 1.);
  gl_FragColor = vec4(c * a, a);
}`;class ot{constructor(t){a(this,"renderer");a(this,"scene",new _);a(this,"camera",new B(J,1,.5,6e3));a(this,"sun",new F(16777215,0));a(this,"bounce",new F(16777215,0));a(this,"natural",new M(16777215,16777215,0));a(this,"artificial",new M(16777215,16777215,0));a(this,"rt");a(this,"post");a(this,"postScene",new _);a(this,"postCam",new k(-1,1,1,-1,0,1));a(this,"place",null);a(this,"eye",new l);a(this,"center",new l);a(this,"radius",100);a(this,"emissive",[]);a(this,"fogU",{tcF:{value:new Float32Array(36)},tcCam:{value:new l}});a(this,"lastShadowDir",new l);a(this,"token",0);a(this,"disposed",!1);a(this,"ro");this.host=t,this.renderer=new D({antialias:!1,alpha:!0,premultipliedAlpha:!0,powerPreference:"high-performance",stencil:!1}),this.renderer.setClearColor(0,0),this.renderer.outputColorSpace=L,this.renderer.toneMapping=I,this.renderer.shadowMap.enabled=!0,this.renderer.shadowMap.type=H,this.renderer.shadowMap.autoUpdate=!1;const e=this.renderer.domElement;Object.assign(e.style,{position:"absolute",inset:"0",width:"100%",height:"100%",pointerEvents:"none"}),t.appendChild(e),this.rt=new U(2,2,{type:G,samples:4,depthBuffer:!0}),this.post=new R({vertexShader:tt,fragmentShader:et,depthTest:!1,depthWrite:!1,transparent:!1,uniforms:{hdrTex:{value:this.rt.texture},expMul:{value:1},Filmic0:{value:new v},Filmic1:{value:new v},CorrHigh:{value:new v(1,1,1,0)},ShiftLow:{value:new v(1,1,1,1)},DesatGamma:{value:new W(1,.42373)},VigParams:{value:new v(1,1,1,0)},VigColor:{value:new l}}}),this.postScene.add(new E(new O(2,2),this.post)),this.camera.up.set(0,0,1),this.sun.castShadow=!0,this.sun.shadow.mapSize.set(2048,2048),this.sun.shadow.bias=-4e-4,this.sun.shadow.normalBias=.04,this.scene.add(this.sun,this.sun.target,this.bounce,this.bounce.target,this.natural,this.artificial),this.natural.position.set(0,0,1),this.artificial.position.set(0,0,1),this.ro=new ResizeObserver(()=>this.resize()),this.ro.observe(t),this.resize()}get loaded(){return!!this.place}async load(t,e,r){const i=++this.token,c=await K(t,Q,r);if(i!==this.token||this.disposed){c.dispose();return}this.unload(),this.place=c,this.center.fromArray(e.center),this.radius=e.radius,this.eye.fromArray(e.eye),c.group.traverse(o=>{const n=o;if(n.isMesh){n.castShadow=!0,n.receiveShadow=!0;for(const w of Array.isArray(n.material)?n.material:[n.material])this.patch(w)}}),this.scene.add(c.group);const s=this.sun.shadow.camera;s.left=-this.radius,s.right=this.radius,s.top=this.radius,s.bottom=-this.radius,s.near=1,s.far=this.radius*6,s.updateProjectionMatrix(),this.lastShadowDir.set(0,0,0)}unload(){this.place&&(this.scene.remove(this.place.group),this.place.dispose(),this.place=null,this.emissive=[])}static viewToward(t,e){const r=new l(e[0]-t[0],e[1]-t[1],e[2]-t[2]).normalize();return{yaw:Math.atan2(-r.x,-r.y)*180/Math.PI,pitch:Math.asin(r.z)*180/Math.PI}}render(t,e,r){if(!this.place||this.disposed)return;const i=r.lastPost;if(!i)return;const c=e.pitch*Math.PI/180,s=e.yaw*Math.PI/180,o=Math.cos(c),n=Math.sin(c),w=Math.cos(s),y=Math.sin(s),S=new l(-y*o,-w*o,n);this.camera.position.copy(this.eye),this.camera.up.set(y*n,w*n,o),this.camera.lookAt(this.eye.clone().add(S));const h=g=>r.value(g,t),p=g=>new q(...r.color(g,t).map(T=>Math.max(0,T))),x=N(t),C=j(t),b=x[2]>-.05?x:C,f=new l(...b).normalize();this.sun.color.copy(p("light_dir_col")),this.sun.intensity=Math.max(0,h("light_dir_mult"))*Math.PI*Math.max(0,Math.min(1,(f.z+.02)*12)),this.sun.position.copy(this.center).addScaledVector(f,this.radius*3),this.sun.target.position.copy(this.center),this.sun.target.updateMatrixWorld(),this.lastShadowDir.distanceToSquared(f)>1e-5&&(this.renderer.shadowMap.needsUpdate=!0,this.lastShadowDir.copy(f));const P=new l(f.x,f.y,.35).normalize();this.bounce.color.copy(p("light_directional_amb_col")),this.bounce.intensity=Math.max(0,h("light_directional_amb_intensity")*(h("light_directional_amb_intensity_mult")||1))*Math.PI,this.bounce.position.copy(this.center).addScaledVector(P,100),this.bounce.target.position.copy(this.center),this.bounce.target.updateMatrixWorld();const z=h("light_natural_amb_up_intensity_mult")||1;this.natural.color.copy(p("light_natural_amb_up_col")).multiplyScalar(Math.max(0,h("light_natural_amb_up_intensity")*z)),this.natural.groundColor.copy(p("light_natural_amb_down_col")).multiplyScalar(Math.max(0,h("light_natural_amb_down_intensity"))),this.natural.intensity=Math.PI,this.artificial.color.copy(p("light_artificial_ext_up_col")).multiplyScalar(Math.max(0,h("light_artificial_ext_up_intensity"))),this.artificial.groundColor.copy(p("light_artificial_ext_down_col")).multiplyScalar(Math.max(0,h("light_artificial_ext_down_intensity"))),this.artificial.intensity=Math.PI*Y,this.fogU.tcF.value.set(r.fogFor(t,this.eye.z)),this.fogU.tcCam.value.copy(this.eye);const d=this.post.uniforms;d.expMul.value=i.expMul,d.Filmic0.value.fromArray(i.Filmic0),d.Filmic1.value.fromArray(i.Filmic1),d.CorrHigh.value.fromArray(i.CorrHigh),d.ShiftLow.value.fromArray(i.ShiftLow),d.DesatGamma.value.fromArray(i.DesatGamma),d.VigParams.value.fromArray(i.VigParams),d.VigColor.value.fromArray(i.VigColor);for(const g of this.emissive)g.emissiveIntensity=X;const m=this.renderer;m.setRenderTarget(this.rt),m.setClearColor(0,0),m.clear(),m.render(this.scene,this.camera),m.setRenderTarget(null),m.clear(),m.render(this.postScene,this.postCam)}dispose(){this.disposed=!0,this.token++,this.ro.disconnect(),this.unload(),this.rt.dispose(),this.post.dispose(),this.renderer.dispose(),this.renderer.forceContextLoss(),this.renderer.domElement.remove()}resize(){const t=this.host.getBoundingClientRect(),e=Math.min(window.devicePixelRatio||1,2),r=Math.max(2,Math.round(t.width*e)),i=Math.max(2,Math.round(t.height*e));this.renderer.setPixelRatio(1),this.renderer.setSize(r,i,!1),this.rt.setSize(r,i),this.camera.aspect=r/i,this.camera.updateProjectionMatrix()}patch(t){var c,s;if(!t||t.userData.tcFog)return;t.userData.tcFog=!0,(t.emissiveMap||t.emissive&&t.emissive.getHex()!==0)&&this.emissive.push(t);const e=(c=t.onBeforeCompile)==null?void 0:c.bind(t),r=(s=t.customProgramCacheKey)==null?void 0:s.bind(t),i=this.fogU;t.onBeforeCompile=(o,n)=>{e==null||e(o,n),o.uniforms.tcF=i.tcF,o.uniforms.tcCam=i.tcCam,o.vertexShader=`varying vec3 vTcWorld;
`+o.vertexShader.replace("#include <worldpos_vertex>",`#include <worldpos_vertex>
vTcWorld = (modelMatrix * vec4(transformed, 1.0)).xyz;`),o.fragmentShader=`varying vec3 vTcWorld;
uniform vec4 tcF[9];
uniform vec3 tcCam;
`+o.fragmentShader.replace("#include <fog_fragment>",Z)},t.customProgramCacheKey=()=>`${r?r():""}|tcfog`,t.needsUpdate=!0}}export{Z as F,et as P,$ as T,tt as a,ot as b};
