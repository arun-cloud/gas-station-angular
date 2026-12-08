import { bootstrapApplication } from '@angular/platform-browser';
import { App } from './app/app';
import { appConfig } from './app/app.config';
import { loadAppConfig } from './app/core/api/app-config';

loadAppConfig()
  .then((config) => bootstrapApplication(App, appConfig(config)))
  .catch((err: unknown) => {
    console.error(err);
    document.body.textContent = 'The app could not start. Check that config.json is deployed.';
  });
