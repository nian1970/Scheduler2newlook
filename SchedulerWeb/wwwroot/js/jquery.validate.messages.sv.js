// Swedish messages for jQuery Validation
if (window.jQuery && jQuery.validator) {
  jQuery.extend(jQuery.validator.messages, {
    required: "Detta fält är obligatoriskt.",
    remote: "Vänligen korrigera detta fält.",
    email: "Ange en giltig e-postadress.",
    url: "Ange en giltig URL.",
    date: "Ange ett giltigt datum.",
    dateISO: "Ange ett giltigt datum (ISO).",
    number: "Ange ett giltigt nummer.",
    digits: "Ange endast siffror.",
    equalTo: "Ange samma värde igen.",
    maxlength: jQuery.validator.format("Ange högst {0} tecken."),
    minlength: jQuery.validator.format("Ange minst {0} tecken."),
    rangelength: jQuery.validator.format("Ange ett värde som är mellan {0} och {1} tecken långt."),
    range: jQuery.validator.format("Ange ett värde mellan {0} och {1}."),
    max: jQuery.validator.format("Ange ett värde som är mindre än eller lika med {0}."),
    min: jQuery.validator.format("Ange ett värde som är större än eller lika med {0}."),
    step: jQuery.validator.format("Ange en multipel av {0}.")
  });
}
