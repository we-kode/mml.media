var P=document.getElementById("player"),L=document.getElementById("listen"),au=P.querySelector("audio"),items=P.querySelectorAll("ol button"),cur=-1;
function play(i){
  if(i<0||i>=items.length){return;}
  if(cur>=0){items[cur].removeAttribute("aria-current");}
  cur=i;items[i].setAttribute("aria-current","true");items[i].scrollIntoView({block:"nearest"});
  au.src=P.dataset.src+i;au.play().catch(function(){});
}
items.forEach(function(b,i){b.onclick=function(){play(i);};});
au.onended=function(){play(cur+1);};
au.onplaying=function(){P.classList.add("playing");};
au.onpause=function(){P.classList.remove("playing");};
L.onclick=function(){
  L.disabled=true;
  fetch(P.dataset.src+"titles",{credentials:"same-origin"})
    .then(function(r){return r.status===410?null:r.ok?r.json():[];},function(){return [];})
    .then(function(t){
      L.hidden=true;
      if(t===null){document.getElementById("gone").hidden=false;return;}
      t.forEach(function(x,i){
        if(x&&items[i]){items[i].querySelector(".title").textContent=x.title;items[i].querySelector(".artist").textContent=x.artist||"";}
      });
      if(P.dataset.single){document.querySelector(".actions").hidden=true;}
      document.body.classList.add("listening");P.hidden=false;play(0);
    });
};
