const c=e=>`
{
  float mgDist = length(mvPosition.xyz);
  float mgBias = ${e} * (0.001 + 0.00012 * mgDist);
  mvPosition.xyz -= mvPosition.xyz / max(mgDist, 1e-4) * min(mgBias, mgDist * 0.5);
  gl_Position = projectionMatrix * mvPosition;
}`,n=new WeakMap;function p(e,o){const i=n.get(e);if(i){i.value=o;return}o<=0||s(e,o)}function f(e){n.has(e)||s(e,0)}function s(e,o){const i={value:o};n.set(e,i);const r=e.onBeforeCompile;e.onBeforeCompile=(t,u)=>{r.call(e,t,u),t.uniforms.uMgDepthBias=i,t.vertexShader=`uniform float uMgDepthBias;
`+t.vertexShader.replace("#include <project_vertex>",`#include <project_vertex>
`+c("uMgDepthBias"))};const a=e.customProgramCacheKey.bind(e);e.customProgramCacheKey=()=>a()+"|mgDepthBias",e.needsUpdate=!0}function g(e){var o;return((o=n.get(e))==null?void 0:o.value)??0}export{g as a,c as d,f as e,p as s};
