'use strict';

// The Dnet.Blazor style pipeline (webpack.app.css.js, appname=dnetBlazor), restricted to the stylesheet:
// css-loader without url() rewriting, autoprefixer through postcss-loader on every @import, and
// mini-css-extract. Same versions, so the bundle is byte-identical to dnet-blazor-styles.css.
const path = require('path');
const MiniCssExtractPlugin = require('mini-css-extract-plugin');

module.exports = {
    optimization: { minimize: true },
    entry: {
        'dnet-styles': path.resolve(__dirname, 'src/Dnet.NetWasm/Components/Assets/styles/dnet-blazor-styles.css'),
    },
    output: {
        path: path.resolve(__dirname, 'src/Dnet.NetWasm/assets'),
        // The entry is CSS only; the JS chunk webpack still writes is removed below.
        filename: '[name].webpack-stub.js',
        clean: false,
    },
    module: {
        rules: [{
            test: /\.css$/,
            use: [
                MiniCssExtractPlugin.loader,
                { loader: 'css-loader', options: { url: false, importLoaders: 1 } },
                { loader: 'postcss-loader', options: { postcssOptions: { plugins: [['autoprefixer']] } } },
            ],
        }],
    },
    plugins: [
        new MiniCssExtractPlugin({ filename: '[name].css' }),
        {
            apply(compiler) {
                compiler.hooks.thisCompilation.tap('RemoveStub', (compilation) => {
                    compilation.hooks.processAssets.tap({ name: 'RemoveStub', stage: Infinity }, (assets) => {
                        for (const name of Object.keys(assets)) {
                            if (name.endsWith('.webpack-stub.js')) compilation.deleteAsset(name);
                        }
                    });
                });
            },
        },
    ],
};
