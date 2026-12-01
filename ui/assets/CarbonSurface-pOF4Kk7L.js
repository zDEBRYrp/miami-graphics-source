import{r as o,j as e}from"./index-Z8p53W6f.js";function g({weaveOpacity:a=.28,glowIntensity:t=.55,vignetteIntensity:r=.4,baseColor:n}){const s=o.useMemo(()=>{const i=`
<svg xmlns='http://www.w3.org/2000/svg' width='8' height='8' viewBox='0 0 8 8'>
  <rect width='4' height='4' x='0' y='0' fill='#2a2f38'/>
  <rect width='4' height='4' x='4' y='4' fill='#2a2f38'/>
  <rect width='4' height='4' x='4' y='0' fill='#1a1f28'/>
  <rect width='4' height='4' x='0' y='4' fill='#1a1f28'/>
  <line x1='0' y1='3.7' x2='4' y2='3.7' stroke='#0e1218' stroke-width='0.4'/>
  <line x1='4' y1='7.7' x2='8' y2='7.7' stroke='#0e1218' stroke-width='0.4'/>
  <line x1='3.7' y1='0' x2='3.7' y2='4' stroke='#3a4250' stroke-width='0.4' opacity='0.55'/>
  <line x1='7.7' y1='4' x2='7.7' y2='8' stroke='#3a4250' stroke-width='0.4' opacity='0.55'/>
</svg>`.trim();return`url("data:image/svg+xml;utf8,${encodeURIComponent(i)}")`},[]);return e.jsxs(e.Fragment,{children:[e.jsx("div",{"aria-hidden":!0,className:"absolute inset-0 pointer-events-none",style:{background:n??"radial-gradient(ellipse at 50% 0%, #2a2e36 0%, #1a1d24 40%, #11141b 100%)"}}),e.jsx("div",{"aria-hidden":!0,className:"absolute inset-0 pointer-events-none",style:{backgroundImage:s,backgroundRepeat:"repeat",backgroundSize:"12px 12px",opacity:a,mixBlendMode:"overlay"}}),e.jsx("div",{"aria-hidden":!0,className:"absolute inset-0 pointer-events-none",style:{background:`radial-gradient(ellipse at 50% 0%, rgba(255,255,255,${.18*t}) 0%, transparent 55%)`}}),e.jsx("div",{"aria-hidden":!0,className:"absolute inset-0 pointer-events-none",style:{background:`radial-gradient(ellipse at 50% 60%, rgba(255,255,255,${.14*t}) 0%, transparent 60%)`}}),e.jsx("div",{"aria-hidden":!0,className:"absolute inset-0 pointer-events-none",style:{background:`radial-gradient(ellipse at 50% 50%, transparent 45%, rgba(0,0,0,${r}) 100%)`}}),e.jsx("div",{"aria-hidden":!0,className:"absolute inset-x-0 top-0 h-px pointer-events-none",style:{background:"linear-gradient(90deg, transparent, rgba(255,255,255,0.32), transparent)"}})]})}export{g as C};
