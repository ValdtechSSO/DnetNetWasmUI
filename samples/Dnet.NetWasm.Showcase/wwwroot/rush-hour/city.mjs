// Station IDs match Transit.Lines. Each light on a rail represents a sampled hop from the worker.
const stops = [[414,193],[361,146],[283,146],[239,102],[285,56],[415,56],[635,56],[739,145],[739,213],
    [655,284],[548,284],[480,248],[376,266],[225,266],[143,186],[505,111],[566,171],[519,202]];
const lines = [[0,1,2,3,4,5,6,7,8,9,10,11,0], [0,12,13,14,5,15,16,17,0]];
const colors = ["#73f1b1", "#ffae6f"];
const width = 900, height = 338;

function path(ctx, points) {
    ctx.beginPath();
    points.forEach(([x,y], i) => i ? ctx.lineTo(x,y) : ctx.moveTo(x,y));
    ctx.stroke();
}
function circle(ctx, x, y, radius, fill) {
    ctx.beginPath(); ctx.arc(x, y, radius, 0, Math.PI * 2); ctx.fillStyle = fill; ctx.fill();
}

function basemap() {
    const layer = document.createElement("canvas");
    layer.width = width * 2; layer.height = height * 2;
    const c = layer.getContext("2d");
    c.scale(2, 2);
    c.fillStyle = "#10242b"; c.fillRect(0,0,width,height);
    c.save(); c.rotate(-0.15);
    for (let x = -50; x < 950; x += 31) {
        for (let y = -25; y < 510; y += 22) {
            const green = (x + 2 * y) % 17 === 0;
            c.fillStyle = green ? "#21413a" : "#1a3036";
            c.fillRect(x+2, y+1, 26, 17);
            c.fillStyle = green ? "#284a40" : "#1e3439";
            c.fillRect(x+3,y+3,10,12);
        }
    }
    c.restore();
    for (const [stroke, thickness] of [["#29474b",29],["#16383f",23],["#20474b",1]]) {
        c.strokeStyle = stroke; c.lineWidth = thickness;
        c.beginPath(); c.moveTo(606,-10); c.bezierCurveTo(671,72,499,100,618,183);
        c.bezierCurveTo(708,251,587,267,640,355); c.stroke();
    }
    c.fillStyle="#829b9b"; c.font="10px system-ui"; c.textAlign="center";
    for (const [label,x,y] of [["LAS HUERTAS",158,62],["DISTRITO NORTE",490,28],["CASCO ANTIGUO",355,214],
        ["ENSANCHE",794,82],["DÁRSENA SUR",565,318]]) c.fillText(label,x,y);
    return layer;
}

export function start(workerUrl, names, session, report) {
    const canvas = document.querySelector("#rh-map");
    const ctx = canvas.getContext("2d");
    const streets = basemap();
    const worker = new Worker(workerUrl, {type:"module", name:"Rush Hour City"});
    let pending = null, failed = false, snapshot, received = 0, lastReport = -Infinity;
    let sent = 0, lastAna = 0, frames = 0, movesDone = 0, fps = 0, actualRate = 0;
    let windowStart = performance.now(), frameId, camera, scale = 1, left = 0, top = 0;
    let previousPopulation = 0, previousClosed, previousPause;
    const fail = message => {
        if (failed || session.disposed) return;
        failed = true; worker.terminate(); report("error|" + message);
    };
    worker.onerror = event => fail(event.message || "Worker failed to load");
    worker.onmessageerror = () => fail("Invalid simulation response");
    worker.onmessage = ({ data }) => {
        if (data.error) { fail(data.error); return; }
        const job = pending;
        pending = null;
        if (session.disposed || !job) return;
        const [population,,closed,paused] = session.settings;
        if (job.population !== population || job.closed !== closed || job.paused !== paused) return;
        const fields = data.split("|");
        const now = performance.now();
        const changed = !snapshot || snapshot.population !== population || snapshot.closed !== closed || snapshot.paused !== paused;
        snapshot = {population, closed, paused, ana:Number(fields[1]), loads:fields[5].split(",").map(Number),
            hops:fields[6].split(",").map(Number).filter(x => x >= 0)};
        received = now;
        movesDone += job.moves + Number(job.ana);
        if (changed || now - lastReport >= 480) {
            report([...fields.slice(0,6), paused ? 0 : actualRate, fps].join("|"));
            lastReport = now;
        }
    };

    function draw(now) {
        const [, ,closed, paused, follow, station] = session.settings;
        const rect = canvas.getBoundingClientRect();
        const dpr = Math.min(2, window.devicePixelRatio || 1);
        const w = Math.max(1, Math.round(rect.width*dpr)), h = Math.max(1, Math.round(rect.height*dpr));
        if (canvas.width !== w || canvas.height !== h) { canvas.width=w; canvas.height=h; }
        ctx.setTransform(dpr,0,0,dpr,0,0);
        ctx.fillStyle="#10242b"; ctx.fillRect(0,0,rect.width,rect.height);
        const focus = stops[snapshot?.ana ?? 11];
        const target = follow ? [focus[0],focus[1],1.85] : [width/2,height/2,1];
        camera ??= [...target];
        const easing = matchMedia("(prefers-reduced-motion: reduce)").matches ? 1 : 0.12;
        for (let i=0;i<3;i++) camera[i] += (target[i]-camera[i])*easing;
        scale = Math.min(rect.width/(width-140), rect.height/height)*camera[2];
        left = rect.width/2-camera[0]*scale; top=rect.height/2-camera[1]*scale;
        ctx.translate(left,top); ctx.scale(scale,scale);
        ctx.drawImage(streets,0,0,width,height);
        const lineCount = (snapshot?.population ?? 0) >= 10000 ? 2 : 1;
        ctx.lineJoin="round"; ctx.lineCap="round";
        for (let l=0;l<lineCount;l++) {
            const points=lines[l].map(id=>stops[id]);
            ctx.lineWidth=9; ctx.strokeStyle="#10232a"; path(ctx,points);
            ctx.lineWidth=4; ctx.strokeStyle=colors[l]; path(ctx,points);
        }
        if (snapshot && !paused) {
            const t=Math.min(1,(now-received)/125);
            ctx.fillStyle="#f1ffe6";
            for (const hop of snapshot.hops) {
                const a=Math.floor(hop/18), b=hop%18;
                let start=stops[a], end=stops[b], u=t;
                // Bypassing Central still follows its tracks.
                if (closed && ((a===11 && b===1)||(a===1 && b===11)||(a===17 && b===12)||(a===12 && b===17))) {
                    if (u<0.5) { end=stops[0]; u*=2; } else { start=stops[0]; u=(u-0.5)*2; }
                }
                circle(ctx,start[0]+(end[0]-start[0])*u,start[1]+(end[1]-start[1])*u,2.4,"#f3ffe5");
            }
        }
        const selected = follow ? snapshot?.ana ?? 11 : station;
        for (let i=0;i<(lineCount===2?18:12);i++) {
            const [x,y]=stops[i];
            const color=i===0 && closed ? "#ff8c83" : i<12 ? colors[0] : colors[1];
            const share=(snapshot?.loads[i] ?? 0)/(snapshot?.population || 1);
            circle(ctx,x,y,6+Math.min(14,share*105),color+"25");
            circle(ctx,x,y,6,"#10252b"); circle(ctx,x,y,4.4,color);
            if (i===selected) {
                ctx.strokeStyle="#fff"; ctx.lineWidth=1.5; ctx.beginPath(); ctx.arc(x,y,11,0,2*Math.PI); ctx.stroke();
            }
            if (rect.width<540 && i!==0 && i!==5 && i!==selected) continue;
            const label=follow && i===selected ? "Ana · "+names[i] : names[i];
            ctx.font=(i===selected?"bold ":"")+Math.max(12,10/scale)+"px system-ui"; ctx.textAlign="center";
            const ly=y+(i===5||i===4||i===6||i===1||i===15?-13:22);
            ctx.lineWidth=4; ctx.strokeStyle="#10242b"; ctx.strokeText(label,x,ly);
            ctx.fillStyle=i===selected?"white":"#d4e4e0"; ctx.fillText(label,x,ly);
        }
        if (closed) {
            const [x,y]=stops[0]; ctx.strokeStyle="#431c22"; ctx.lineWidth=2;
            path(ctx,[[x-3,y-3],[x+3,y+3]]); path(ctx,[[x+3,y-3],[x-3,y+3]]);
        }
    }
    function frame(now) {
        if (session.disposed || failed) return;
        const [population,rate,closed,paused] = session.settings;
        const changed = population!==previousPopulation || closed!==previousClosed || paused!==previousPause;
        if (!pending && (changed || now-sent>=125)) {
            const elapsed = changed ? 0 : Math.min(now-sent,250);
            if (population!==previousPopulation || previousPause!==paused) {
                lastAna=now; windowStart=now; frames=0; movesDone=0; actualRate=0;
            }
            const ana=!paused && now-lastAna>=1800;
            if (ana) lastAna=now;
            const moves=paused ? 0 : Math.floor(rate*elapsed/1000);
            pending={population,closed,paused,ana,moves};
            worker.postMessage([population,moves,closed,ana]);
            previousPopulation=population; previousClosed=closed; previousPause=paused; sent=now;
        }
        frames++;
        if (now-windowStart>=1000) {
            fps=Math.round(frames*1000/(now-windowStart));
            actualRate=Math.round(movesDone*1000/(now-windowStart));
            frames=0; movesDone=0; windowStart=now;
        }
        draw(now);
        frameId=requestAnimationFrame(frame);
    }
    function pick(event) {
        const r=canvas.getBoundingClientRect();
        const x=(event.clientX-r.left-left)/scale, y=(event.clientY-r.top-top)/scale;
        const index=stops.findIndex(([sx,sy],i)=>(i<12 || snapshot?.population>=10000) && Math.hypot(sx-x,sy-y)<15/scale);
        if (index>=0) report("station|"+index);
    }
    canvas.addEventListener("click",pick);
    frameId=requestAnimationFrame(frame);
    return () => { cancelAnimationFrame(frameId); canvas.removeEventListener("click",pick); worker.terminate(); };
}
