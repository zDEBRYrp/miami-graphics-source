import{S as t,D as r,f as i}from"./three.module-C3HO_ieS.js";import{d as s}from"./depthBias-BY_ZezgE.js";function l(){const e=Math.min(2,window.devicePixelRatio||1);return new t({uniforms:{uStep:{value:13*e},uRadius:{value:1.3*e},uBias:{value:3}},vertexShader:`
      uniform float uBias;
      void main() {
        vec4 mvPosition = modelViewMatrix * vec4(position, 1.0);
        gl_Position = projectionMatrix * mvPosition;
        ${s("uBias")}
      }`,fragmentShader:`
      uniform float uStep;
      uniform float uRadius;
      void main() {
        // шахматный сдвиг рядов - точки ложатся ровнее, без полос
        vec2 p = gl_FragCoord.xy;
        float row = floor(p.y / uStep);
        p.x += mod(row, 2.0) * uStep * 0.5;
        vec2 c = mod(p, uStep) - 0.5 * uStep;
        float d = length(c);
        float core = 1.0 - smoothstep(uRadius - 0.5, uRadius + 0.5, d);
        float rim = (1.0 - smoothstep(uRadius + 0.3, uRadius + 1.3, d)) - core;
        float a = max(core, rim * 0.45);
        if (a < 0.02) discard;
        vec3 col = mix(vec3(0.0), vec3(1.6), core / max(a, 1e-3));
        gl_FragColor = vec4(col, a);
      }`,transparent:!0,depthWrite:!1,depthTest:!0,side:r,toneMapped:!1})}function n(e,o){const a=new i(e,o);return a.renderOrder=15,a.raycast=()=>{},a.userData.dots=!0,a}export{n as a,l as d};
