function LabReporter() {
  const cases = [];
  this.onSpecComplete = (_, r) => cases.push([r.suite.join(' ')+' '+r.description,
    r.skipped ? 'Skipped' : r.success ? 'Passed' : 'Failed']);
  this.onRunComplete = () => {
    if (process.env.LAB_RESULTS) require('fs').writeFileSync(process.env.LAB_RESULTS, JSON.stringify(cases));
  };
}
module.exports = function (config) {
  config.set({
    basePath: '',
    frameworks: ['jasmine', '@angular-devkit/build-angular'],
    plugins: [
      {'reporter:lab': ['type', LabReporter]},
      require('karma-jasmine'),
      require('karma-chrome-launcher'),
      require('karma-jasmine-html-reporter'),
      require('karma-coverage'),
      require('@angular-devkit/build-angular/plugins/karma')
    ],
    client: {
      jasmine: {},
      clearContext: false
    },
    jasmineHtmlReporter: {
      suppressAll: true
    },
    coverageReporter: {
      dir: process.env.LAB_COVERAGE || require('path').join(__dirname, './coverage'),
      subdir: '.',
      file: 'cobertura-coverage.xml', // <-- Добавили имя файла
      reporters: [
        { type: 'html' },
        { type: 'lcovonly' },
        { type: 'text-summary' },
        { type: 'cobertura', file: 'cobertura-coverage.xml' }
      ]
    },
    reporters: ['progress', 'kjhtml', 'lab'],
    browsers: ['Chrome'],
    restartOnFileChange: true
  });
};