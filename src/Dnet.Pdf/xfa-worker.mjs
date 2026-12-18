// Optional browser host for XFA, AcroForm and document jobs. Only use with individually reviewed scripts.
// The page never evaluates source. Document strings never enter HTML.
// Field-scoped Acrobat compatibility. Every read uses the current transaction snapshot.
function acrobat(input, lookup, read, write) {
    const { fields, target, activity, types, pages } = input;
    const names = Object.keys(fields);
    const number = value => {
        if (typeof value === "number" && Number.isFinite(value)) return value;
        const text = String(value).trim();
        if (!text) return 0;
        if (!/^[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:e[+-]?\d+)?$/i.test(text) || !Number.isFinite(Number(text)))
            throw new Error("Expected numeric field");
        return Number(text);
    };
    const cache = new Map();
    function getField(name) {
        const path = Object.hasOwn(fields,name) ? name : lookup(name);
        if (path==null || !Object.hasOwn(fields,path)) return null;
        if (!cache.has(path)) cache.set(path,Object.freeze({
            name: path, type: types?.[path] ?? "text",
            get valueAsString() { return String(read(path)); },
            get value() {
                const s = this.valueAsString;
                return s.trim() && Number.isFinite(Number(s)) ? Number(s) : s;
            },
            set value(value) { write(path,value); },
            getArray() { return [this]; },
            isBoxChecked(index) { return index === 0 && !["Off","","0"].includes(this.valueAsString); }
        }));
        return cache.get(path);
    }
    const doc = Object.freeze({ getField, numFields:names.length, numPages:pages,
        getNthFieldName: index => names[index] ?? null });
    const event = { name:activity, type:"Field", target:getField(target), targetName:target,
        willCommit:true, rc:true, get value() { return read(target); }, set value(v) { write(target,v); } };
    const fixed = (value, decimals, style) => {
        if (!Number.isInteger(decimals) || decimals<0 || decimals>20 || ![0,1,2,3].includes(style))
            throw new RangeError("Invalid format");
        let [whole,fraction] = number(value).toFixed(decimals).split(".");
        if (style===0 || style===2) whole = whole.replace(/\B(?=(\d{3})+(?!\d))/g,style===0 ? "," : ".");
        return whole + (fraction ? (style>=2 ? "," : ".")+fraction : "");
    };
    function printf(format,...args) {
        let i=0;
        return format.replace(/%%|%(?:,([0-3]))?(0)?(\d{1,4})?(?:\.(\d{1,2}))?([dfs])/g,
            (token,style,zero,width,digits,kind) => {
                if (token==="%%") return "%";
                const arg=args[i++];
                let s = kind==="s" ? String(arg) : fixed(kind==="d" ? Math.trunc(number(arg)) : arg,
                    kind==="d" ? 0 : Number(digits ?? 6),Number(style || 1));
                if (zero && s.startsWith("-")) return "-"+s.slice(1).padStart(Number(width)-1,"0");
                return s.padStart(Number(width),zero ? "0" : " ");
            });
    }
    function aggregate(operation,list) {
        const keys=Array.isArray(list) ? list : list.split(/\s*,\s*/);
        const values=keys.map(key=>number(getField(key).value));
        if (!values.length) throw new Error("Missing operands");
        switch(operation) {
            case "SUM": case "AVG": event.value=values.reduce((a,b)=>a+b,0)/(operation==="AVG" ? values.length : 1); break;
            case "PRD": event.value=values.reduce((a,b)=>a*b,1); break;
            case "MIN": event.value=Math.min(...values); break;
            case "MAX": event.value=Math.max(...values); break;
            default: throw new Error("Unsupported aggregate");
        }
    }
    function formatNumber(decimals,style,negative,currencyStyle,currency,prepend) {
        if (event.value==="") return;
        const n=number(event.value);
        const s=fixed(Math.abs(n),decimals,style);
        const amount=prepend ? currency+s : s+currency;
        event.value=n<0 ? (negative>=2 ? "("+amount+")" : "-"+amount) : amount;
    }
    function validate(low,min,high,max) {
        if (event.value==="") return;
        const n=number(event.value);
        if (low && n<number(min) || high && n>number(max)) event.rc=false;
    }
    function keystroke(decimals,style) {
        if (event.value==="") return;
        const decimal = style>=2 ? "," : ".";
        const grouping = style===0 ? "," : style===2 ? "." : "";
        const [whole,fraction="",extra] = String(event.value).trim().split(decimal);
        const groups = grouping ? whole.split(grouping) : [whole];
        if (extra!==undefined || !/^[+-]?\d+$/.test(groups[0]) || !/^\d*$/.test(fraction) ||
            fraction.length>decimals || groups.length>1 && groups[0].replace(/^[+-]/,"").length>3 ||
            groups.slice(1).some(g=>!/^\d{3}$/.test(g))) event.rc=false;
    }
    // A caller can supply reviewed, deterministic replies. Never open modal UI from the document.
    function messageBox(message,title="",icon=0,buttons=0) {
        const match=input.answers.find(item=>item.message===message && item.title===title &&
            item.icon===icon && item.buttons===buttons);
        if (!match) throw new Error("Unanswered form message");
        return match.reply;
    }
    function alert(message,icon,buttons,title) {
        if (typeof message==="object")
            return messageBox(message.cMsg,message.cTitle,message.nIcon,message.nType);
        return messageBox(message,title,icon,buttons);
    }
    return { doc, event, util:Object.freeze({printf}), aggregate, formatNumber, validate, number,
        keystroke, messageBox, app:Object.freeze({alert}) };
}

function calculate(script, acrobat) {
    "use strict";
    const send = self.postMessage.bind(self);
    self.onmessage = ({ data: input }) => {
        const { fields, target, activity, model } = input;
        const classic = model === "AcroForm";
        const property = !classic && ["presence","access","mandatory"].includes(activity);
        let required, result;
        try {
            const nodes = new Map(), root = Object.create(null);
            const children=new Map(), siblings=new Map();
            function collection(list) {
                return Object.freeze(Object.assign(list,{ item:i=>list[i] ?? null }));
            }
            const parentOf = path => path.slice(0, path.lastIndexOf(".") + 1);
            const scope = parentOf(target);
            function read(path) {
                if (!property && path === target && result !== undefined) return result;
                if (fields[path] === null) {
                    required = path;
                    throw new Error("Unresolved field");
                }
                return fields[path];
            }
            function write(path,next) {
                if (property || path !== target) throw new Error("Read-only input");
                result = next;
            }
            if (!classic) Object.keys(fields).forEach(path=>{
                let parent = root, prefix = "";
                path.split(".").forEach(step=>{
                    const [, name, index] = /^([^\[\]]+)\[(\d+)\]$/.exec(step);
                    prefix += (prefix ? "." : "") + step;
                    if (!nodes.has(prefix)) {
                        const node = Object.assign(Object.create(null), { name, index: Number(index), parent, somExpression: prefix });
                        nodes.set(prefix, node);
                        if (!children.has(parent)) children.set(parent,[]);
                        children.get(parent).push(node);
                        const group=parentOf(prefix)+name;
                        if (!siblings.has(group)) siblings.set(group,[]);
                        siblings.get(group).push(node);
                        if (!(name in parent)) parent[name] = node;
                    }
                    parent = nodes.get(prefix);
                });
                Object.defineProperty(parent, "rawValue", {
                    get() { return read(path); },
                    set(next) { write(path,next); }
                });
            });
            const current = nodes.get(target);
            children.forEach(list=>collection(list));
            siblings.forEach(list=>collection(list.sort((a,b)=>a.index-b.index)));
            const empty=collection([]);
            function resolveNodes(expression,base=scope,origin=current) {
                if (typeof expression!=="string" || expression.length>1024) throw new Error("Invalid SOM path");
                const absolute=/^(?:xfa\.form\.|\$form\.)/.test(expression);
                const relative=expression==="$" || expression.startsWith("$.");
                if (absolute) base="";
                let path=expression.replace(/^(?:xfa\.form\.|\$form\.)/,"");
                if (relative) {
                    let at=origin;
                    path=path.slice(1).replace(/^\./,"");
                    while (path==="parent" || path.startsWith("parent.")) {
                        at=at?.parent;
                        path=path.slice(6).replace(/^\./,"");
                    }
                    if (!at) return empty;
                    if (!path) return collection([at]);
                    base=at===root ? "" : at.somExpression+".";
                }
                const parts=path.split(".");
                if (parts.length>64) return empty;
                // Resolve relative instance offsets against the matching enclosing subform.
                for (let i=0;i<parts.length;i++) {
                    const offset=/^(.+)\[([+-]\d+)\]$/.exec(parts[i]);
                    if (!offset) continue;
                    let at=origin;
                    while (at && at.name!==offset[1]) at=at.parent;
                    if (!at || at.index+Number(offset[2])<0) return empty;
                    parts[i]=offset[1]+"["+(at.index+Number(offset[2]))+"]";
                }
                const pattern=parts.map(p=>p.includes("[") ? p : p+"[0]").join(".");
                for (let prefix=base;;prefix=parentOf(prefix.slice(0,-1))) {
                    const query=prefix+pattern;
                    if (!query.includes("[*]")) {
                        if (nodes.has(query)) return collection([nodes.get(query)]);
                    } else {
                        const steps=query.split("."), list=[];
                        nodes.forEach((node,name)=>{
                            const actual=name.split(".");
                            if (steps.length===actual.length && steps.every((p,i)=>
                                p===actual[i] || p.endsWith("[*]") && p.slice(0,-3)===actual[i].split("[")[0]))
                                list.push(node);
                        });
                        if (list.length) return collection(list);
                    }
                    if (!prefix || absolute || relative) return empty;
                }
            }
            const form=Object.freeze({ ...root, nodes:children.get(root) ?? empty,
                resolveNodes, resolveNode:path=>resolveNodes(path)[0] ?? null });
            const api=acrobat(input,name=>classic ? null : form.resolveNode(name)?.somExpression,read,write);
            const host = Object.freeze({ name:"Dnet.Pdf",messageBox:api.messageBox });
            const xfa = Object.freeze({ ...form, form, host, event: Object.freeze({ name: activity, target: current }) });
            if (current) Object.assign(current,api.doc,{resolveNodes,resolveNode:form.resolveNode});
            if (property) Object.defineProperty(current,activity,{
                set(value) {
                    if (typeof value !== "string") throw new Error("Invalid field property");
                    result=value;
                }
            });
            nodes.forEach((node,path)=>{
                node.className=Object.hasOwn(fields,path) ? "field" : "subform";
                node.nodes=children.get(node) ?? empty;
                node.all=siblings.get(parentOf(path)+node.name);
                if (node.className==="subform") node.instanceManager=Object.freeze({ count:node.all.length });
                if (node!==current) {
                    const base = Object.hasOwn(fields,path) ? parentOf(path) : path+".";
                    node.resolveNodes = expr=>resolveNodes(expr,base,node);
                    node.resolveNode = expr=>resolveNodes(expr,base,node)[0] ?? null;
                }
                Object.freeze(node);
            });
            Object.freeze(root);
            if (!classic) Object.defineProperty(self,"$form",{ value:form });
            Object.entries(current?.parent ?? {}).forEach(([name,node])=>{
                if (node?.somExpression && nodes.has(node.somExpression) && /^[A-Za-z_$][\w$]*$/.test(name) && !(name in self) && name !== "xfa")
                    Object.defineProperty(self, name, { value: node });
            });
            const returned = script.call(classic ? api.doc : current, classic ? undefined : xfa, current,
                api.event, api.util, api.aggregate, api.formatNumber, api.validate, api.number, api.keystroke, api.app);
            if (required) throw new Error("Unresolved dependency");
            if (classic && !api.event.rc) { send({ rejected:true }); return; }
            if (property && result === undefined) throw new Error("Missing property assignment");
            if (result === undefined) result = classic ? fields[target] : returned;
            if (activity==="validate" && !api.event.rc) result=false;
            if (typeof result === "boolean") result = Number(result);
            if (result === null) result = "";
            if ((!Number.isFinite(result) && typeof result !== "string") || String(result).length > 4096)
                throw new Error("Expected scalar");
            send({ value: String(result) });
        } catch {
            send(required ? { require: required } : { error: "Calculation failed" });
        }
    };
}

// Runs only in the opaque-origin frame. Each request gets a fresh worker and message port.
function bootstrap() {
    window.onmessage = event => {
        if (event.source !== parent || event.ports.length !== 1) return;
        window.onmessage = null;
        const port = event.ports[0];
        let worker, url, timer;
        const finish = message => {
            clearTimeout(timer);
            worker?.terminate();
            if (url) URL.revokeObjectURL(url);
            port.postMessage(message);
            port.close();
        };
        try {
            const { program, input, timeout } = event.data;
            url = URL.createObjectURL(new Blob([program], { type: "text/javascript" }));
            worker = new Worker(url);
            timer = setTimeout(() => finish({ error: "Timeout" }), timeout);
            port.onmessage = () => finish({ error: "Canceled" });
            worker.onerror = () => finish({ error: "Worker execution failed" });
            worker.onmessage = ({ data }) => finish(data);
            worker.postMessage(input);
        } catch {
            finish({ error: "Worker unavailable" });
        }
    };
}

const frameContent = '<meta http-equiv="Content-Security-Policy" content="default-src \'none\'; ' +
    'script-src \'unsafe-inline\'; worker-src blob:; connect-src \'none\'; base-uri \'none\'">' +
    '<script>(' + bootstrap.toString() + ')()</script>';

// authorize must synchronously approve the exact source and target. The request contains private data.
export async function evaluateXfa(request, { authorize, timeoutMs = 1500, signal, answers = [] } = {}) {
    signal?.throwIfAborted();
    if (typeof request !== "string" || request.length > 2097152 ||
        !Number.isInteger(timeoutMs) || timeoutMs < 10 || timeoutMs > 10000)
        throw new RangeError("Invalid XFA request or timeout");
    const { source, target, fields, activity = "calculate", model = "XFA", types, pages } = JSON.parse(request);
    if (typeof source !== "string" || source.length > 16384 || typeof target !== "string" ||
        !Object.hasOwn(fields, target) || authorize?.(source, target, activity, model) !== true)
        throw new Error("XFA script not authorized");
    const buttons = [[1],[1,2],[3,4],[2,3,4]];
    if (!Array.isArray(answers) || answers.length>16 || answers.some(a=>
        typeof a.message!=="string" || a.message.length>4096 || typeof a.title!=="string" || a.title.length>256 ||
        !Number.isInteger(a.icon) || a.icon<0 || a.icon>3 || !Number.isInteger(a.buttons) ||
        !buttons[a.buttons]?.includes(a.reply))) throw new RangeError("Invalid form message policy");
    const program = '"use strict";(' + calculate.toString() + ')(function(xfa,$,event,util,AFSimple_Calculate,AFNumber_Format,AFRange_Validate,AFMakeNumber,AFNumber_Keystroke,app){\n' +
        source + '\n},' + acrobat.toString() + ');';
    return runWorker(program, { fields, target, activity, model, types, pages, answers }, timeoutMs, signal, data => {
        if (typeof data?.value === "string" && data.value.length <= 4096) return { value: data.value };
        if (model==="AcroForm" && data?.rejected===true) return { rejected:true };
        if (typeof data?.require === "string" && Object.hasOwn(fields, data.require) &&
            fields[data.require] === null) return { require: data.require };
        throw new Error("XFA calculation failed");
    });
}

// Scope markers model a reviewed trusted function. They only allow collecting proposals.
// The application authorizes each operation independently in PdfAcrobatJob.Execute.
function automate(script) {
    const send = self.postMessage.bind(self);
    self.onmessage = ({data:{pages,activity,bindings,actions,fields}}) => {
        const commands = [];
        const groups = [];
        let depth = 0, invalid = false, page = 0, count = 0;
        const fail = () => { invalid = true; throw new Error("Invalid operation"); };
        const synchronous = value => value?.then ? fail() : value;
        const app = Object.freeze({
            trustedFunction(fn) {
                if (typeof fn !== "function") fail();
                return function(...args) {
                    const previous = depth;
                    depth = 1;
                    try { return synchronous(fn.apply(this,args)); }
                    finally {
                        if (depth !== 1) invalid = true;
                        depth = previous;
                    }
                };
            },
            beginPriv() { if (!depth || depth >= 32) fail(); depth++; },
            endPriv() { if (depth <= 1) fail(); depth--; },
            execMenuItem(item) {
                if (item !== "Print") fail();
                doc.print();
            }
        });
        function request(operation, options, range) {
            if (depth <= 1 || count++ >= 32) fail();
            if (typeof options === "string") options = { cPath: options };
            const printing = operation === "print";
            if (!options || typeof options !== "object" || Array.isArray(options) ||
                Object.keys(options).some(k => !(range && (k==="nStart" || k==="nEnd") ||
                    !printing && k==="cPath" || printing && k==="bUI" && typeof options.bUI==="boolean"))) fail();
            const { nStart:first=0, nEnd:last=pages-1, cPath:name="" } = options;
            if (!Number.isInteger(first) || !Number.isInteger(last) || first<0 || first>last || last>=pages ||
                typeof name !== "string" || name.length>128 || (printing ? name!=="" :
                !/^[a-z0-9][a-z0-9._ -]*$/i.test(name) || name.includes("..") ||
                !name.toLowerCase().endsWith(operation==="exportAsXFDF" ? ".xfdf" : ".pdf"))) fail();
            (actions ? groups[groups.length-1] : commands).push({operation,name,first,last});
        }
        const fieldObjects = new Map();
        function getField(name) {
            if (!fields || !Object.hasOwn(fields,name)) return null;
            if (!fieldObjects.has(name)) fieldObjects.set(name,Object.freeze({
                name, value:fields[name], valueAsString:fields[name], doc
            }));
            return fieldObjects.get(name);
        }
        const methods = Object.freeze({
            numPages: pages,
            get pageNum() { return page; },
            getField,
            saveAs: options => request("saveAs", options, false),
            exportAsXFDF: options => request("exportAsXFDF", options, false),
            extractPages: (options,nEnd,cPath) => request("extractPages",
                typeof options==="number" ? { nStart:options,nEnd,cPath } : options, true),
            print: (options={},nStart,nEnd) => request("print",
                typeof options==="boolean" ? { bUI:options,nStart,nEnd } : options, true)
        });
        // Sequences may store custom properties on this document. Keep built-in methods
        // read-only and discard all user state with the worker.
        const doc = actions ? Object.defineProperties({},Object.getOwnPropertyDescriptors(methods)) : methods;
        try {
            // Optional host aliases for calls to folder-level helpers such as saveCopy(this, name).
            // Only a fixed document method is bound. No host code or handles enter the worker.
            for (const [name,method] of bindings) {
                if (name in self) fail();
                Object.defineProperty(self, name, {value:app.trustedFunction((target,...args) => {
                    if (target !== doc) fail();
                    app.beginPriv();
                    try { return doc[method](...args); }
                    finally { app.endPriv(); }
                })});
            }
            if (actions) {
                function advance(i) {
                    if (i !== groups.length || invalid || depth) fail();
                    const current = actions[i];
                    groups.push([]);
                    page = current.page;
                    const target = current.field == null ? doc :
                        getField(current.field) ?? Object.freeze({name:current.field, doc});
                    const type = current.field != null ? "Field" :
                        current.activity.startsWith("Page") ? "Page" : "Doc";
                    const name = type==="Page" ? current.activity.slice(4) :
                        current.activity.replace(/^Mouse/,"Mouse ");
                    return Object.freeze({target,type,name});
                }
                synchronous(script.call(doc,app,undefined,advance));
                if (groups.length !== actions.length) fail();
            } else {
                const event = Object.freeze({target:doc, type:"Doc", name:activity});
                synchronous(script.call(doc,app,event));
            }
            if (invalid || depth) fail();
            send({ commands: JSON.stringify(actions ? groups : commands) });
        } catch { send({ error:"Invalid document action" }); }
    };
}

export async function evaluateAcrobat(request, { authorize, timeoutMs = 1500, signal, trustedFunctions = {} } = {}) {
    signal?.throwIfAborted();
    if (typeof request!=="string" || request.length>131072 ||
        !Number.isInteger(timeoutMs) || timeoutMs<10 || timeoutMs>10000)
        throw new RangeError("Invalid Acrobat request or timeout");
    const {source,target,activity,model,pages} = JSON.parse(request);
    if (model!=="Acrobat" || typeof source!=="string" || !source.length || source.length>16384 ||
        typeof target!=="string" || !Number.isInteger(pages) || pages<1 || pages>10000 ||
        !["Open","WillSave","DidSave","WillPrint","DidPrint","WillClose"].includes(activity) ||
        authorize?.(source,target,activity,model)!==true) throw new Error("Document script not authorized");
    const program = '"use strict";(' + automate.toString() + ')(function(app,event){\n' + source + '\n});';
    return runAutomation(program,{pages,activity},trustedFunctions,timeoutMs,signal);
}

// All sources are reviewed before the first script starts. Named document definitions share
// one lexical scope. Event bodies have separate locals and can access those definitions.
export async function evaluateAcrobatSequence(request, {authorize, timeoutMs=1500, signal, trustedFunctions={}}={}) {
    signal?.throwIfAborted();
    if (typeof request!=="string" || request.length>4194304 ||
        !Number.isInteger(timeoutMs) || timeoutMs<10 || timeoutMs>10000)
        throw new RangeError("Invalid Acrobat sequence or timeout");
    const {actions,fields,model,pages} = JSON.parse(request);
    if (model!=="AcrobatSequence" || !Array.isArray(actions) || !actions.length || actions.length>32 ||
        !Number.isInteger(pages) || pages<1 || pages>10000 || !fields || typeof fields!=="object" ||
        Array.isArray(fields) || Object.keys(fields).length>128 ||
        Object.values(fields).some(v=>typeof v!=="string" || v.length>4096))
        throw new Error("Invalid document sequence");
    const events = ["Open","WillSave","DidSave","WillPrint","DidPrint","WillClose",
        "PageOpen","PageClose","MouseEnter","MouseExit","MouseDown","MouseUp","Focus","Blur"];
    const body = [];
    const metadata = [];
    for (const {source,target,activity,page,field} of actions) {
        if (typeof source!=="string" || !source.length || source.length>16384 ||
            typeof target!=="string" || !events.includes(activity) || !Number.isInteger(page) ||
            page<0 || page>=pages || field!=null && typeof field!=="string" ||
            authorize?.(source,target,activity,model,Object.freeze({page,field}))!==true)
            throw new Error("Sequence script not authorized");
        body.push("event=advance("+metadata.length+");\n");
        if (activity==="Open" && target.startsWith("JavaScript/")) body.push(source,"\n;\n");
        else body.push("if ((function(){\n",source,"\n}).call(this)?.then) throw new Error();\n");
        metadata.push({activity,page,field});
    }
    const program = '"use strict";(' + automate.toString() + ')(function(app,event,advance){\n' +
        body.join("") + '\n});';
    return runAutomation(program,{pages,actions:metadata,fields},trustedFunctions,timeoutMs,signal);
}

function runAutomation(program,input,trustedFunctions,timeoutMs,signal) {
    const bindings = Object.entries(trustedFunctions);
    if (bindings.length>32 || bindings.some(([name,method]) =>
        !/^[A-Za-z_$][A-Za-z0-9_$]{0,62}$/.test(name) || ["app","event","arguments"].includes(name) ||
        !["saveAs","print","extractPages","exportAsXFDF"].includes(method)))
        throw new RangeError("Invalid trusted function binding");
    return runWorker(program, {...input,bindings}, timeoutMs, signal, data => {
        if (typeof data?.commands!=="string" || data.commands.length>32768)
            throw new Error("Document action failed");
        return data.commands;
    });
}

async function runWorker(program, input, timeoutMs, signal, validate) {
    const frame = document.createElement("iframe");
    frame.hidden = true;
    frame.setAttribute("sandbox", "allow-scripts");
    frame.srcdoc = frameContent;
    const { port1, port2 } = new MessageChannel();
    let timer, cancel;
    try {
        return await new Promise((resolve, reject) => {
            cancel = () => reject(signal.reason);
            signal?.addEventListener("abort", cancel, { once: true });
            signal?.throwIfAborted();
            timer = setTimeout(() => reject(new Error("Timeout")), timeoutMs);
            port1.onmessage = ({ data }) => {
                try {
                    if (data?.error === "Timeout") throw new Error("Timeout");
                    resolve(validate(data));
                } catch (error) { reject(error); }
            };
            frame.onload = () => frame.contentWindow.postMessage(
                { program, input, timeout: timeoutMs }, "*", [port2]);
            document.body.append(frame);
        });
    } finally {
        clearTimeout(timer);
        signal?.removeEventListener("abort", cancel);
        port1.postMessage("stop");
        port1.close();
        port2.close();
        frame.remove();
    }
}
