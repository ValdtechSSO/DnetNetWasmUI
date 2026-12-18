// Embedded desktop adapter. The host supplies a JSON array of [name, value]
// pairs and a random basename. No PDF text is used as an instruction.
function editForm(doc, leaf, changes, probe) {
    if (!doc || doc.documentFileName !== leaf) throw Error("Unexpected active document");
    var fields = [], i, field;
    for (i = 0; i < changes.length; i++) {
        field = doc.getField(changes[i][0]);
        if (!field || field.name !== changes[i][0] || field.type !== "text" || field.readonly || field.password)
            throw Error("Not an editable text control");
        fields.push(field);
    }
    for (i = 0; i < fields.length; i++) fields[i].value = changes[i][1];
    doc.calculateNow();
    if (probe) doc.dnetApprove();
    return "DNET_OK";
}

// macOS JavaScript for Automation. Resolve only the UUID-named working copy.
function run(argv) {
    var acrobat = Application("com.adobe.Acrobat.Pro");
    acrobat.open(Path(argv[0]));
    var target = acrobat.documents.byName(leaf);
    if (!target.exists()) throw Error("Acrobat did not open the working copy");
    try {
        var script = "(function(){if(app.viewerType!=='Exchange-Pro')throw Error('Acrobat Pro required');" +
            "return (" + editForm.toString() + ")(this," + JSON.stringify(leaf) + "," +
            JSON.stringify(changes).replace(/\u2028/g, "\\u2028").replace(/\u2029/g, "\\u2029") + "," + probe + ");}).call(this)";
        if (acrobat.doScript(script) !== "DNET_OK") throw Error("Acrobat action failed");
        target.save();
    } finally {
        target.close({saving: "no"});
    }
}

// Windows Script Host. A visible AVDoc dispatches the document open event.
// PDSaveFull writes to a new temporary file. Never close another user's session.
function runWindows(input, output) {
    var av = new ActiveXObject("AcroExch.AVDoc");
    if (!av.Open(input, "")) throw Error("Acrobat could not open the working copy");
    try {
        var pd = av.GetPDDoc();
        editForm(pd.GetJSObject(), leaf, changes, probe);
        if (!pd.Save(1, output)) throw Error("Acrobat could not save the working copy");
    } finally {
        av.Close(true);
    }
}

if (typeof WScript !== "undefined") runWindows(WScript.Arguments(0), WScript.Arguments(1));
