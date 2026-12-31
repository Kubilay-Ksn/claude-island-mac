'use strict';
const { contextBridge, ipcRenderer } = require('electron');
contextBridge.exposeInMainWorld('bruecke', {
  empfange: f => ipcRenderer.on('stand', (e, s) => f(s)),
  maus: f => ipcRenderer.on('maus', (e, p) => f(p)),
  ort: f => ipcRenderer.on('ort', (e, o) => f(o)),
  leer: f => ipcRenderer.on('leer', () => f()),
  form: f => ipcRenderer.send('form', f),
  tu: (was, daten) => ipcRenderer.send('tu', was, daten)
});
