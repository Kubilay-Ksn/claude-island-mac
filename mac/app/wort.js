'use strict';
// Deutsch oder Englisch. Ohne eigene Wahl im Menü gilt die Sprache des Systems.
let englisch = false;
module.exports = { S: (deutsch, english) => englisch ? english : deutsch, setze: an => { englisch = an; }, istEnglisch: () => englisch };
