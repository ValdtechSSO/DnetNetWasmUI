// Contract tests for the adapters. These do not count as a run in Acrobat.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";
import vm from "node:vm";

const source = readFileSync(new URL("./native-acrobat.js", import.meta.url), "utf8");
const literal = '") ; throw Error("not code"); //\n\u2028ñ';
function fixture({wrong = false, locked = false, save = true, probe = false} = {}) {
    const calls = [];
    const leaf = "temporary.pdf";
    const fields = {
        customer: {type:"text", name:"customer", value:"original"},
        notes: {type:"text", name:"notes", value:"", readonly:locked}
    };
    const doc = {
        documentFileName:wrong ? "someone-else.pdf" : leaf,
        getField: name => fields[name],
        calculateNow: () => calls.push("calculate"),
        dnetApprove: () => calls.push("approve")
    };
    const target = {
        exists: () => true,
        save() { calls.push("save"); if (!save) throw Error("save failed"); },
        close(options) { assert.equal(options.saving,"no"); calls.push("close"); }
    };
    const mac = {
        open(input) { assert.equal(input,leaf); calls.push("open"); },
        documents: { byName(name) { assert.equal(name,leaf); return target; } },
        doScript(script) { return vm.runInNewContext(script,{...doc,app:{viewerType:"Exchange-Pro"}}); }
    };
    function ActiveXObject(id) {
        assert.equal(id,"AcroExch.AVDoc");
        return {
            Open(input) { assert.equal(input,leaf); calls.push("open"); return true; },
            GetPDDoc: () => ({
                GetJSObject: () => doc,
                Save(flags, file) {
                    assert.equal(flags,1);
                    assert.equal(file,"output.pdf");
                    calls.push("save");
                    return save;
                }
            }),
            Close(discard) { assert.equal(discard,true); calls.push("close"); }
        };
    }
    const environment = { ActiveXObject, Application: () => mac, Path: path => path, leaf,
        changes:[["customer",literal],["notes","ok"]], probe };
    vm.runInNewContext(source,environment);
    return { fields, calls,
        mac: () => environment.run([leaf]),
        windows: () => environment.runWindows(leaf,"output.pdf") };
}

for (const os of ["mac","windows"]) {
    test(os+" saves the intended copy and preserves literal strings", () => {
        const f=fixture();
        f[os]();
        assert.equal(f.fields.customer.value,literal);
        assert.deepEqual(f.calls,["open","calculate","save","close"]);
    });
    test(os+" calls the document helper only for the synthetic probe", () => {
        const f=fixture({probe:true});
        f[os]();
        assert.deepEqual(f.calls,["open","calculate","approve","save","close"]);
    });
    for (const reason of ["wrong","locked"]) {
        test(os+" aborts before any write for "+reason, () => {
            const f=fixture({[reason]:true});
            assert.throws(f[os],/Unexpected active document|Not an editable text control/);
            assert.equal(f.fields.customer.value,"original");
            assert.deepEqual(f.calls,["open","close"]);
        });
    }
    test(os+" closes the working copy after a failed save", () => {
        const f=fixture({save:false});
        assert.throws(f[os],/save/);
        assert.equal(f.calls.at(-1),"close");
    });
}
